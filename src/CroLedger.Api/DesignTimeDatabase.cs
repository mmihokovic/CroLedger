using CroLedger.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CroLedger.Api;

public sealed class DesignTimeDatabase : IDesignTimeDbContextFactory<CroLedgerDb>
{
    public CroLedgerDb CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__CroLedger")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__CroCrap")
            ?? "Host=127.0.0.1;Port=1;Database=croledger;Username=croledger";
        return new(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options);
    }
}
