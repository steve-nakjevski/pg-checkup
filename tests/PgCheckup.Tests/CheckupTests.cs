using Npgsql;

namespace PgCheckup.Tests;

/// <summary>Tests for the report as a whole, where the advice of two checks can meet.</summary>
public class CheckupTests(PostgresFixture postgres)
{
    private const string Products = "create table products (id int primary key, category text);";

    private const string UseTheIndex =
        """
        set enable_seqscan = off;
        select * from products where category = 'toys';
        select pg_stat_force_next_flush();
        """;

    [Theory]
    // One of the two is used, so the other one is a duplicate and unused at the same time.
    [InlineData("create index a on products (category);" + UseTheIndex + "create index b on products (category);", "a")]
    [InlineData("create index b on products (category);" + UseTheIndex + "create index a on products (category);", "b")]
    // Neither is used, so both are duplicates and unused.
    [InlineData("create index a on products (category); create index b on products (category);", "a")]
    // The unique one must stay, even when the other one does all the work.
    [InlineData("create index a on products (category);" + UseTheIndex + "create unique index b on products (category);", "b")]
    public async Task Running_all_the_sql_in_the_report_keeps_one_of_two_identical_indexes(string indexes, string kept)
    {
        var connectionString = await postgres.CreateDatabaseAsync(Products + indexes);

        foreach (var sql in await AllSqlAsync(connectionString))
        {
            await PostgresFixture.ExecuteAsync(connectionString, sql);
        }

        Assert.Equal([kept, "products_pkey"], await IndexesAsync(connectionString));
    }

    private static async Task<List<string>> AllSqlAsync(string connectionString)
    {
        await using var session = await ReadOnlySession.OpenAsync(connectionString);
        return [.. (await Checkup.RunAsync(session)).SelectMany(result => result.Findings).Select(finding => finding.Sql)];
    }

    private static async Task<string[]> IndexesAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "select array_agg(indexname::text order by indexname) from pg_indexes where tablename = 'products'", connection);
        return (string[])(await command.ExecuteScalarAsync())!;
    }
}
