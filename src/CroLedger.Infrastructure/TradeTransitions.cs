using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record TransitionCommand(Guid Id, int ExpectedVersion, string Source, string Task, string Action,
    DateOnly On, string Evidence, DateOnly? ConfirmedDue = null);

public sealed record CrossingFacts(DateOnly Date, decimal BeforeEur, decimal ChangeEur, decimal AfterEur,
    decimal ExcessEur, decimal LimitEur, string Digest);

public sealed record TransitionFacts(string Rules, int Year, bool Flat, DateOnly PeriodEnd, string Profile,
    CrossingFacts? Receipts, CrossingFacts? Domestic, DateOnly? Registration, string? RegistrationEvidence,
    LimitReceipt[] Payments, SupplyLine[] Supplies, string? SupplyEvidence)
{
    // Persist the original proposals even when later rule versions change the calculation.
    public TransitionSchedule Schedule { get; init; } =
        TransitionSchedule.Propose(Receipts?.Date, Domestic?.Date, Registration, PeriodEnd, Flat);

    internal TransitionFacts SetRegistration(DateOnly? on, string? evidence) => this with
    {
        Registration = on, RegistrationEvidence = evidence,
        Schedule = TransitionSchedule.Propose(Receipts?.Date, Domestic?.Date, on, PeriodEnd, Flat)
    };
    public bool Active => Schedule.Rpo != null || Schedule.Ppdv != null;
}

public sealed record CaseRevision(int Version, string Task, string Action, DateOnly On, string Evidence,
    DateOnly? ConfirmedDue, string Actor, DateTimeOffset SavedAt, string Source, TransitionFacts Facts);
public sealed record TransitionTask(string Key, NotificationDates? Dates, string Stage, string Timing,
    DateOnly? ConfirmedDue, DateOnly? LastOn, bool Correction, bool Changed);
public sealed record TransitionView(int Version, string Source, TransitionFacts Facts, bool Acknowledged,
    TransitionTask[] Tasks, CaseRevision[] History);

public sealed partial class TurnoverMonitor
{
    private static RuleViolation CaseInvalid() => new("caseInvalid");
    private static RuleViolation CaseStale() => new("caseStale", 409);

    private static CrossingFacts? Crossing(LimitReading reading, Func<DateOnly, object> entries)
    {
        if (reading.ExceededOn is not { } date) return null;
        var before = reading.BeforeEur!.Value;
        var change = reading.DayEur!.Value;
        return new(date, before, change, before + change, before + change - reading.LimitEur,
            reading.LimitEur, Digest(entries(date)));
    }

    private async Task<TransitionView> Transition(string oib, TradeYear profile, KprEntry[] active,
        LimitReading reading, LimitReceipt[] payments, LimitReading vat, SupplyLine[] lines,
        SupplyConfirmation? review, CancellationToken ct)
    {
        var revisions = await db.TransitionEvents.AsNoTracking().Where(e => e.Oib == oib && e.Year == profile.Year)
            .OrderByDescending(e => e.Version).ToArrayAsync(ct);
        var history = revisions.Select(e =>
        {
            var cmd = BusinessDirectory.FromJson<TransitionCommand>(e.Request);
            var prior = BusinessDirectory.FromJson<TransitionFacts>(e.Snapshot);
            return new CaseRevision(e.Version, cmd.Task, cmd.Action, cmd.On, cmd.Evidence, cmd.ConfirmedDue,
                e.Actor, e.SavedAt, Digest(prior), prior);
        }).ToArray();
        var last = history.FirstOrDefault()?.Facts;
        var flat = profile.HasFlatRate || profile.Periods.Length == 0;
        var periodEnd = profile.Periods.FirstOrDefault(p => p.State == TradeState.Closed &&
            profile.Periods.Any(f => f.Flat && f.To < p.From))?.From.AddDays(-1) ?? new DateOnly(profile.Year, 12, 31);
        var receiptCrossing = flat ? Crossing(reading, d => active.Where(e => e.ReceivedOn <= d).ToArray()) : null;
        var domestic = Crossing(vat, d => lines.Where(l => l.Date <= d).ToArray());
        var facts = new TransitionFacts(TransitionSchedule.Rules, profile.Year, flat, periodEnd,
            Digest(new { oib, profile.DemoDefault, profile.Periods }), receiptCrossing, domestic,
            last?.Registration, last?.RegistrationEvidence, receiptCrossing == null ? [] : payments,
            lines.Where(l => l.Date == domestic?.Date && l.Treatment is "include" or "adjustment").ToArray(),
            domestic == null ? null : review?.Evidence);
        var source = Digest(facts);
        var acknowledged = history.TakeWhile(h => h.Source == source).Any(h => h.Action == "acknowledge");
        var tasks = new List<TransitionTask>();
        foreach (var key in new[] { "rpo", "ppdv" })
        {
            var dates = key == "rpo" ? facts.Schedule.Rpo : facts.Schedule.Ppdv;
            var previous = history.FirstOrDefault(h => h.Task == key);
            var signature = TaskSource(facts, key);
            var changed = previous != null && history.TakeWhile(h => h.Version >= previous.Version)
                .Any(h => TaskSource(h.Facts, key) != signature);
            var correction = changed && previous!.Action is "file" or "receive" or "decide";
            if (dates == null && !correction) continue;
            var reset = changed || previous?.Action == "amend";
            var stage = reset ? "open" : previous?.Action ?? "open";
            var confirmed = reset ? null : previous?.ConfirmedDue;
            var due = confirmed ?? dates?.ProposedDue;
            var timing = stage is "file" or "receive" or "decide" ? "filed" :
                due == null ? "verify" : due < clock.Today ? "late" : due == clock.Today ? "today" : "upcoming";
            tasks.Add(new(key, dates, stage, timing, confirmed, reset ? null : previous?.On, correction, changed));
        }
        return new(history.FirstOrDefault()?.Version ?? 0, source, facts, acknowledged, tasks.ToArray(), history);
    }

    // A later, independent cause belongs in the case history but must not reopen an earlier filing.
    private static string TaskSource(TransitionFacts facts, string key)
    {
        var schedule = facts.Schedule;
        if (key == "ppdv")
            return Digest(new { facts.Rules, facts.Profile, facts.Domestic, facts.Supplies, facts.SupplyEvidence,
                schedule.Ppdv });

        // Include both sources if they establish loss on the same day.
        var receiptCause = facts.Receipts != null && facts.Receipts.Date == schedule.LostOn;
        var vatCause = schedule.VatFrom != null && schedule.VatFrom == schedule.LostOn;
        return Digest(new
        {
            facts.Rules, facts.Profile, schedule.Rpo, schedule.BooksFrom, schedule.AdvancesFrom, schedule.AssessmentBy,
            Receipt = receiptCause ? facts.Receipts : null,
            Registration = vatCause ? facts.Registration : null,
            RegistrationEvidence = vatCause ? facts.RegistrationEvidence : null,
            Domestic = vatCause && facts.Registration == null ? facts.Domestic : null,
            SupplyEvidence = vatCause && facts.Registration == null ? facts.SupplyEvidence : null
        });
    }

    private async Task Append(string oib, TransitionFacts facts, TransitionCommand cmd, string actor, CancellationToken ct)
    {
        db.TransitionEvents.Add(new() { Id = cmd.Id, Oib = oib, Year = facts.Year,
            Version = cmd.ExpectedVersion + 1, Request = JsonSerializer.Serialize(cmd),
            Snapshot = JsonSerializer.Serialize(facts), Actor = actor, SavedAt = clock.Now });
        await db.SaveChangesAsync(ct);
    }

    // Called after the posting is flushed, under the same installation lock and transaction.
    internal async Task Observe(int year, string actor, CancellationToken ct)
    {
        if (year < FlatRateTax.FirstYear || year > FlatRateTax.LastYear || year > clock.Today.Year ||
            await directory.GetTaxpayer(ct) is not { Form: TaxpayerForm.Obrt } taxpayer) return;
        var view = (await Read(year, ct, includeForecast: false)).Transition;
        if ((!view.Facts.Active && view.Version == 0) || view.History.FirstOrDefault()?.Source == view.Source) return;
        await Append(taxpayer.Oib, view.Facts, new(Guid.CreateVersion7(), view.Version, view.Source, "case",
            view.Version == 0 ? "detected" : "recalculated", clock.Today, ""), actor, ct);
    }

    public async Task<int> RecordTransition(int year, TransitionCommand cmd, string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        if (cmd.Id == Guid.Empty || cmd.On > clock.Today || cmd.On < new DateOnly(year, 1, 1)) throw CaseInvalid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var taxpayer = await directory.RequireObrtProfile(ct);
        var prior = await db.TransitionEvents.AsNoTracking().SingleOrDefaultAsync(e => e.Id == cmd.Id, ct);
        if (prior != null)
            return prior.Year == year && prior.Oib == taxpayer.Oib && prior.Request == JsonSerializer.Serialize(cmd)
                ? prior.Version : throw CaseStale();
        await db.RequireOpenYear(year, ct);
        var view = (await Read(year, ct, includeForecast: false)).Transition;
        if (cmd.ExpectedVersion != view.Version || cmd.Source != view.Source) throw CaseStale();
        var facts = view.Facts;
        if (cmd.Action != "acknowledge") Validation.Require(cmd.Evidence, 500, "caseInvalid");
        if (cmd.Task == "case")
        {
            if (cmd.ConfirmedDue != null) throw CaseInvalid();
            facts = cmd.Action switch
            {
                "acknowledge" when facts.Active && !view.Acknowledged && cmd.On == clock.Today && cmd.Evidence == "" => facts,
                "register" when facts.Flat && cmd.On.Year == year && facts.Registration != cmd.On =>
                    facts.SetRegistration(cmd.On, cmd.Evidence),
                "remove" when facts.Registration != null && cmd.On >= facts.Registration =>
                    facts.SetRegistration(null, null),
                _ => throw CaseInvalid()
            };
        }
        else
        {
            var task = view.Tasks.SingleOrDefault(t => t.Key == cmd.Task) ?? throw CaseInvalid();
            if (task.Dates == null)
            {
                if (!task.Correction || cmd.Action != "resolve" || cmd.ConfirmedDue != null ||
                    cmd.On < view.History.First(h => h.Task == task.Key).On) throw CaseInvalid();
            }
            else if (cmd.Action == "amend")
            {
                if (task.Stage == "open" || cmd.ConfirmedDue != null || cmd.On < task.LastOn) throw CaseInvalid();
            }
            else
            {
                var next = task.Stage switch { "open" or "resolve" => "review", "review" => "file",
                    "file" => "receive", "receive" => "decide", _ => null };
                if (next == null || cmd.Action != next || cmd.On < task.Dates.Trigger || cmd.On < task.LastOn ||
                    cmd.ConfirmedDue == null || cmd.ConfirmedDue < task.Dates.Trigger ||
                    (cmd.Action != "review" && task.ConfirmedDue != cmd.ConfirmedDue)) throw CaseInvalid();
            }
        }
        await Append(taxpayer.Oib, facts, cmd, actor, ct);
        await tx.CommitAsync(ct);
        return view.Version + 1;
    }
}
