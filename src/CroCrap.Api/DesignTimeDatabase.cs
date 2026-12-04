using CroCrap.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CroCrap.Api;

public sealed class DesignTimeDatabase : IDesignTimeDbContextFactory<CroCrapDb>
{
    public CroCrapDb CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__CroCrap")
            ?? "Host=127.0.0.1;Port=1;Database=crocrap;Username=crocrap";
        return new(new DbContextOptionsBuilder<CroCrapDb>().UseNpgsql(connection).Options);
    }
}
