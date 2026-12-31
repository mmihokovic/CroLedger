using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class ImportBatch
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Digest { get; init; }
    public required byte[] Original { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
    public int Added { get; init; }
    public int Duplicates { get; init; }
}

internal sealed class ImportedCustomer
{
    public required string Identity { get; init; }
    public required string Fingerprint { get; init; }
    public Guid CustomerId { get; init; }
    public Guid? BatchId { get; init; }
    public required string SourceFile { get; init; }
    public string? SourceLocation { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

internal sealed class ImportProposal
{
    public required string Identity { get; init; }
    public required string Fingerprint { get; init; }
    public Guid BatchId { get; init; }
    public required string Section { get; init; }
    public int Position { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    internal DbSet<ImportProposal> ImportProposals => Set<ImportProposal>();
    internal DbSet<ImportedCustomer> ImportedCustomers => Set<ImportedCustomer>();

    private static void ConfigureImports(ModelBuilder builder)
    {
        builder.Entity<ImportedCustomer>(entity =>
        {
            entity.ToTable("customer_imports");
            entity.HasKey(c => c.Identity);
            entity.HasOne<CustomerRecord>().WithOne().HasForeignKey<ImportedCustomer>(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ImportBatch>().WithMany().HasForeignKey(c => c.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ImportBatch>(entity =>
        {
            entity.ToTable("import_batches");
            entity.Property(b => b.Id).ValueGeneratedNever();
            entity.HasIndex(b => b.Digest).IsUnique();
            entity.HasIndex(b => b.SavedAt);
        });
        builder.Entity<ImportProposal>(entity =>
        {
            entity.ToTable("import_proposals");
            entity.HasKey(p => p.Identity);
            entity.HasOne<ImportBatch>().WithMany().HasForeignKey(p => p.BatchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(p => new { p.BatchId, p.Section, p.Position }).IsUnique();
        });
    }
}
