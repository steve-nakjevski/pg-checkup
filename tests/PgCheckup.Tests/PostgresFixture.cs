using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PgCheckup.Tests.PostgresFixture))]

namespace PgCheckup.Tests;

/// <summary>One PostgreSQL container for all tests. Each test gets its own database.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    // The data lives in memory. It is thrown away after the tests, and this starts much faster.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithTmpfsMount("/var/lib/postgresql")
        .Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    /// <summary>Creates a new database, runs the setup SQL in it, and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync(string setupSql)
    {
        var name = "test_" + Guid.NewGuid().ToString("N");
        await ExecuteAsync(_container.GetConnectionString(), $"create database {name}");

        var connectionString = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = name,
            // Npgsql would keep a connection open for every database, until the server has none left.
            Pooling = false,
        }.ConnectionString;
        await ExecuteAsync(connectionString, setupSql);
        return connectionString;
    }

    public static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
