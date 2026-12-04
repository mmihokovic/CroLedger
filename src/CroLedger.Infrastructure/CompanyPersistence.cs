using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<BookAccount> BookAccounts => Set<BookAccount>();
    internal DbSet<JournalEntry> Journal => Set<JournalEntry>();
    internal DbSet<JournalLine> JournalLines => Set<JournalLine>();
    internal DbSet<CompanyOpenItem> OpenItems => Set<CompanyOpenItem>();
    internal DbSet<CompanyBankStatement> BankStatements => Set<CompanyBankStatement>();
    internal DbSet<CompanyBankLine> BankLines => Set<CompanyBankLine>();
    internal DbSet<CompanyUser> CompanyUsers => Set<CompanyUser>();

    private static void ConfigureCompany(ModelBuilder builder)
    {
        builder.Entity<BookAccount>(entity =>
        {
            entity.ToTable("book_accounts");
            entity.HasKey(row => row.Code);
            entity.Property(row => row.Code).HasMaxLength(12);
            entity.Property(row => row.Name).HasMaxLength(150);
        });
        builder.Entity<JournalEntry>(entity =>
        {
            entity.ToTable("journal_entries");
            entity.HasIndex(row => new { row.Kind, row.SourceId }).IsUnique();
            entity.HasIndex(row => row.Date);
            entity.HasMany(row => row.Lines).WithOne(row => row.Entry).HasForeignKey(row => row.EntryId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<JournalLine>(entity =>
        {
            entity.ToTable("journal_lines", table => table.HasCheckConstraint("journal_line_one_side",
                "(\"Debit\" > 0 AND \"Credit\" = 0) OR (\"Debit\" = 0 AND \"Credit\" > 0)"));
            entity.HasOne<BookAccount>().WithMany().HasForeignKey(row => row.Account).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CompanyOpenItem>().WithMany().HasForeignKey(row => row.OpenItemId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<CompanyOpenItem>(entity =>
        {
            entity.ToTable("company_open_items");
            entity.HasIndex(row => new { row.Kind, row.PartnerIdentifier, row.Number });
            entity.HasIndex(row => row.InvoiceId).IsUnique();
            entity.HasOne<InvoiceRecord>().WithMany().HasForeignKey(row => row.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<CompanyBankStatement>(entity =>
        {
            entity.ToTable("company_bank_statements");
            entity.HasIndex(row => row.Reference).IsUnique();
            entity.HasIndex(row => row.Sequence).IsUnique();
            entity.HasIndex(row => row.CsvSha256).IsUnique();
            entity.HasMany(row => row.Lines).WithOne().HasForeignKey(row => row.StatementId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<CompanyBankLine>(entity =>
        {
            entity.ToTable("company_bank_lines");
            entity.HasIndex(row => row.TransactionId).IsUnique();
            entity.HasIndex(row => row.EntryId).IsUnique();
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(row => row.EntryId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<CompanyUser>(entity =>
        {
            entity.ToTable("company_users");
            entity.HasIndex(row => row.Username).IsUnique();
        });
    }
}

internal sealed class BookAccount
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public AccountPurpose Purpose { get; init; }
}

internal sealed class JournalEntry
{
    public Guid Id { get; init; }
    public EntryKind Kind { get; init; }
    public Guid SourceId { get; init; }
    public DateOnly Date { get; init; }
    public required string Reference { get; init; }
    public required string Description { get; init; }
    public required string PostedBy { get; init; }
    public DateTimeOffset PostedAt { get; init; }
    public List<JournalLine> Lines { get; init; } = [];
}

internal sealed class JournalLine
{
    public long Id { get; set; }
    public Guid EntryId { get; set; }
    public JournalEntry Entry { get; set; } = null!;
    public required string Account { get; init; }
    public decimal Debit { get; init; }
    public decimal Credit { get; init; }
    public Guid? OpenItemId { get; init; }
}

internal sealed class CompanyOpenItem
{
    public Guid Id { get; init; }
    public OpenItemKind Kind { get; init; }
    public required string Partner { get; init; }
    public required string PartnerIdentifier { get; init; }
    public required string Number { get; init; }
    public DateOnly DocumentDate { get; init; }
    public DateOnly AccountingDate { get; init; }
    public DateOnly DueDate { get; init; }
    public DateOnly? ReceivedOn { get; init; }
    public required string Currency { get; init; }
    public decimal Amount { get; init; }
    public decimal OriginalEuro { get; init; }
    public decimal? NetEuro { get; init; }
    public decimal? VatEuro { get; init; }
    public decimal? VatRate { get; init; }
    public DateOnly? VatDate { get; init; }
    public decimal? DeductibleVatEuro { get; init; }
    public decimal OpenAmount { get; set; }
    public decimal OpenEuro { get; set; }
    public DateOnly? SettledThrough { get; set; }
    public Guid? InvoiceId { get; init; }
    public string? DocumentName { get; init; }
    public byte[]? DocumentContent { get; init; }
    public string? ChannelReference { get; init; }
    public string? FiscalisationReference { get; init; }
    public string? ReceiptSnapshot { get; init; }
    public string? InputSha256 { get; init; }
}

internal sealed class CompanyBankStatement
{
    public Guid Id { get; init; }
    public int Sequence { get; init; }
    public required string Reference { get; init; }
    public decimal OpeningBalance { get; init; }
    public decimal ClosingBalance { get; init; }
    public DateOnly FirstDate { get; init; }
    public DateOnly LastDate { get; init; }
    public required string Csv { get; init; }
    public required string CsvSha256 { get; init; }
    public required string ImportedBy { get; init; }
    public DateTimeOffset ImportedAt { get; init; }
    public List<CompanyBankLine> Lines { get; init; } = [];
}

internal sealed class CompanyBankLine
{
    public Guid Id { get; init; }
    public Guid StatementId { get; init; }
    public required string TransactionId { get; init; }
    public DateOnly Date { get; init; }
    public decimal Amount { get; init; }
    public required string Reference { get; init; }
    public Guid? EntryId { get; set; }
    public string? MatchJson { get; set; }
}

internal sealed class CompanyUser
{
    public Guid Id { get; init; }
    public required string Username { get; init; }
    public required string PasswordHash { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}
