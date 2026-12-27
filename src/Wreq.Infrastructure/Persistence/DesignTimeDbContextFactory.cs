using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Wreq.Infrastructure.Persistence;

/// <summary>Used only by the <c>dotnet ef</c> tool to create migrations.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<WreqDbContext>
{
    public WreqDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<WreqDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
