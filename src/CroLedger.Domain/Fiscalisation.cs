namespace CroLedger.Domain;

public enum InvoiceAudience { Business, Consumer, PublicProcurement }
public enum InvoicePaymentMethod { Transfer, Cash, Card }
public enum FiscalRoute { Ordinary, ElectronicInvoice, PublicProcurement, ConsumerFiscalisation, Article39Receipt }
public enum FiscalChannel { External, Intermediary, OwnAccessPoint }
public enum ElectronicKind { Invoice, Advance, Credit, Final }
public enum FiscalAction { Exchange, IssueFiscalisation, ReceiptFiscalisation, Collection, Rejection }

public static class Fiscalisation
{
    private static readonly DateOnly FirstStage = new(2026, 1, 1);
    private static readonly DateOnly SecondStage = new(2027, 1, 1);

    public static FiscalRoute Classify(DateOnly date, VatStatus vatStatus, OpenItemKind direction, InvoiceAudience audience,
        bool domestic, InvoicePaymentMethod payment, bool article39)
    {
        if (date == default || !Enum.IsDefined(direction) || !Enum.IsDefined(audience) || !Enum.IsDefined(payment) ||
            !Enum.IsDefined(vatStatus) || (direction == OpenItemKind.Payable && audience == InvoiceAudience.Consumer))
            throw new RuleViolation("electronicInvoiceFields");
        if (article39 && (!domestic || date < FirstStage || audience != InvoiceAudience.Business ||
            direction != OpenItemKind.Receivable || payment == InvoicePaymentMethod.Transfer))
            throw new RuleViolation("article39Conditions");
        if (audience == InvoiceAudience.PublicProcurement)
            return FiscalRoute.PublicProcurement;
        if (!domestic || date < FirstStage)
            return FiscalRoute.Ordinary;
        if (audience == InvoiceAudience.Consumer)
            return FiscalRoute.ConsumerFiscalisation;
        if (vatStatus == VatStatus.Unknown)
            throw new RuleViolation("needsVatStatus");

        var requiresInvoice = direction == OpenItemKind.Payable || vatStatus == VatStatus.Registered || date >= SecondStage;
        if (article39 && !requiresInvoice)
            throw new RuleViolation("article39Conditions");
        if (article39)
            return FiscalRoute.Article39Receipt;
        return requiresInvoice ? FiscalRoute.ElectronicInvoice : FiscalRoute.Ordinary;
    }

    public static DateOnly ReportingDeadline(DateOnly eventDate) => new DateOnly(eventDate.Year, eventDate.Month, 20).AddMonths(1);

    public static DateOnly ReceiptDeadline(DateOnly receiptDate) => WorkingDaysAfter(receiptDate, 5);
    public static DateOnly ReconnectDeadline(DateOnly interruptedOn) => WorkingDaysAfter(interruptedOn, 2);

    private static DateOnly WorkingDaysAfter(DateOnly receiptDate, int count)
    {
        var easter = Easter(receiptDate.Year);
        var date = receiptDate;
        for (var days = 0; days < count;)
        {
            date = date.AddDays(1);
            if (date.Year != easter.Year)
                easter = Easter(date.Year);
            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !PublicHoliday(date, easter))
                days++;
        }
        return date;
    }

    internal static bool OfficeClosed(DateOnly date) =>
        date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || PublicHoliday(date, Easter(date.Year));

    private static bool PublicHoliday(DateOnly day, DateOnly easter) => (day.Month, day.Day) is
        (1, 1) or (1, 6) or (5, 1) or (5, 30) or (6, 22) or (8, 5) or (8, 15) or (11, 1) or (11, 18) or (12, 25) or (12, 26)
        || day == easter.AddDays(1) || day == easter.AddDays(60);

    private static DateOnly Easter(int year)
    {
        // Gregorian computus using the Meeus/Jones/Butcher algorithm.
        var lunarCycle = year % 19;
        var century = year / 100;
        var yearWithinCentury = year % 100;
        var centuryCorrection = (century - (century + 8) / 25 + 1) / 3;
        var moon = (19 * lunarCycle + century - century / 4 - centuryCorrection + 15) % 30;
        var weekday = (32 + 2 * (century % 4) + 2 * (yearWithinCentury / 4) - moon - yearWithinCentury % 4) % 7;
        var leapCorrection = (lunarCycle + 11 * moon + 22 * weekday) / 451;
        var date = moon + weekday - 7 * leapCorrection + 114;
        return new(year, date / 31, date % 31 + 1);
    }
}
