using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace PlayVia.Infrastructure.Persistence;

public sealed class PlayViaDbContextFactory : IDesignTimeDbContextFactory<PlayViaDbContext>
{
    public PlayViaDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .Build();

        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseNpgsql(DatabaseConfiguration.GetConnectionString(configuration))
            .Options;

        return new PlayViaDbContext(options);
    }
}
