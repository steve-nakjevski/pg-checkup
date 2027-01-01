using Npgsql;

namespace PgCheckup;

/// <summary>
/// A connection with one open read-only transaction. All checks run inside it,
/// so PostgreSQL itself rejects any attempt to change data.
/// </summary>
public sealed class ReadOnlySession : IAsyncDisposable
{
    private readonly NpgsqlConnection _connection;

    private ReadOnlySession(NpgsqlConnection connection) => _connection = connection;

    public static async Task<ReadOnlySession> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("begin transaction read only", connection);
            await command.ExecuteNonQueryAsync();
            return new ReadOnlySession(connection);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<List<T>> QueryAsync<T>(string sql, Func<NpgsqlDataReader, T> map)
    {
        await using var command = new NpgsqlCommand(sql, _connection);
        await using var reader = await command.ExecuteReaderAsync();

        var rows = new List<T>();
        while (await reader.ReadAsync())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    /// <summary>Closes the connection. The open transaction is rolled back.</summary>
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
