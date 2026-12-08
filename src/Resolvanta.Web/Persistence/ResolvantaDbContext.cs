using Microsoft.EntityFrameworkCore;

namespace Resolvanta.Web.Persistence;

internal sealed class ResolvantaDbContext(DbContextOptions<ResolvantaDbContext> options)
    : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("resolvanta");
    }
}
