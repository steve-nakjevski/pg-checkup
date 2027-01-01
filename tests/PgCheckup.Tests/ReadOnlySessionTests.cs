using Npgsql;

namespace PgCheckup.Tests;

public class ReadOnlySessionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_server_rejects_any_change()
    {
        var connectionString = await postgres.CreateDatabaseAsync("create table items (id int)");
        await using var session = await ReadOnlySession.OpenAsync(connectionString);

        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => session.QueryAsync("insert into items values (1) returning id", row => row.GetInt32(0)));

        Assert.Equal(PostgresErrorCodes.ReadOnlySqlTransaction, exception.SqlState);
    }
}
