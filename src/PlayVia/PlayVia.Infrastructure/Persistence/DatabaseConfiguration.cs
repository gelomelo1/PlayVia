using Microsoft.Extensions.Configuration;
using Npgsql;

namespace PlayVia.Infrastructure.Persistence;

internal static class DatabaseConfiguration
{
    public static string GetConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("PlayVia");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var portText = configuration["Database:Port"] ?? "5432";
        if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
        {
            throw new InvalidOperationException("Database:Port must be between 1 and 65535.");
        }

        // Building the connection string escapes delimiters in passwords correctly.
        return new NpgsqlConnectionStringBuilder
        {
            Host = Required(configuration, "Host"),
            Port = port,
            Database = Required(configuration, "Name"),
            Username = Required(configuration, "Username"),
            Password = Required(configuration, "Password"),
            Timeout = 5,
            CommandTimeout = 30
        }.ConnectionString;
    }

    private static string Required(IConfiguration configuration, string key)
    {
        var value = configuration[$"Database:{key}"];
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException(
                $"Set Database:{key} or provide ConnectionStrings:PlayVia.");
    }
}
