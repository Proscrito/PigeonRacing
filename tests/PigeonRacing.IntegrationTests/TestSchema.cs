using Npgsql;
using Xunit;

namespace PigeonRacing.IntegrationTests;

internal sealed class TestSchema(NpgsqlDataSource admin, string name, string connectionString) : IAsyncDisposable
{
    public string ConnectionString { get; } = connectionString;

    public static async Task<TestSchema> CreateAsync(CancellationToken cancellationToken)
    {
        var configured = Environment.GetEnvironmentVariable("ConnectionStrings__PigeonRacing");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configured), "No PostgreSQL integration test connection configured.");
        var name = $"test_{Guid.NewGuid():N}";
        var settings = new NpgsqlConnectionStringBuilder(configured) { SearchPath = name, Pooling = false };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"CREATE SCHEMA {name}", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return new TestSchema(NpgsqlDataSource.Create(settings.ConnectionString), name, settings.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await using var dataSource = admin;
        await using var command = dataSource.CreateCommand($"DROP SCHEMA {name} CASCADE");
        await command.ExecuteNonQueryAsync();
    }
}
