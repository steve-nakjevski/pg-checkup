using Npgsql;
using PgCheckup.Checks;

namespace PgCheckup.Tests;

/// <summary>The demo server loads pg_stat_statements. The shared test server does not.</summary>
public class SlowQueriesTests(PostgresFixture postgres, DemoDatabase demo) : IClassFixture<DemoDatabase>
{
    [Theory]
    [InlineData("select 1")]
    [InlineData("create extension pg_stat_statements")]
    public async Task Says_so_when_the_server_does_not_load_the_extension(string setupSql)
    {
        var result = await RunAsync(await postgres.CreateDatabaseAsync(setupSql));

        Assert.Contains("shared_preload_libraries", result.NotChecked);
        Assert.Empty(result.Findings);
    }

    [Fact]
    public async Task Says_so_when_the_extension_is_missing_in_this_database()
    {
        var result = await RunAsync(await demo.CreateDatabaseAsync("no_extension"));

        Assert.Contains("create extension pg_stat_statements", result.NotChecked);
        Assert.DoesNotContain("shared_preload_libraries", result.NotChecked);
    }

    [Fact]
    public async Task Reports_only_slow_queries_that_ran_often()
    {
        var connectionString = await demo.CreateDatabaseAsync("slow_queries");
        // The extension can live in any schema.
        await PostgresFixture.ExecuteAsync(
            connectionString, """create schema "Stats"; create extension pg_stat_statements schema "Stats";""");

        // The number of columns makes PostgreSQL count these as different queries.
        await RunManyTimesAsync(connectionString, 5, "select pg_sleep(0.06)");
        await RunManyTimesAsync(connectionString, 5, "/* page:home */ select pg_sleep(0.08), 1");
        await RunManyTimesAsync(connectionString, 1, "select pg_sleep(0.06), 1, 2");
        await RunManyTimesAsync(connectionString, 5, "select 1, 2, 3, 4");
        await RunManyTimesAsync(connectionString, 5, "do $$ begin perform pg_sleep(0.06); end $$");

        var findings = (await RunAsync(connectionString)).Findings;

        // The query that took the most time in total comes first. Newer versions of PostgreSQL leave out the comment.
        Assert.Equal(
            ["select pg_sleep($1), $2", "select pg_sleep($1)"],
            findings.Select(f => f.Subject.Replace("/* page:home */ ", "")));
        Assert.Contains("5 times", findings[0].Problem);
        Assert.Empty(await demo.RunInPsqlAsync(findings[0].Sql!));
    }

    [Fact]
    public async Task Leaves_out_the_queries_of_pg_checkup_itself()
    {
        var connectionString = await demo.CreateDatabaseAsync("own_queries");
        await PostgresFixture.ExecuteAsync(connectionString, "create extension pg_stat_statements");

        await using (var session = await ReadOnlySession.OpenAsync(connectionString))
        {
            for (var i = 0; i < 5; i++)
            {
                await session.QueryAsync("-- A slow check\nselect pg_sleep(0.06)::text;\n", row => row.GetString(0));
            }
        }

        Assert.Empty((await RunAsync(connectionString)).Findings);
    }

    [Fact]
    public async Task Says_so_when_the_user_cannot_see_all_queries()
    {
        await PostgresFixture.ExecuteAsync(demo.ConnectionString, "create role reader login password 'reader'");
        var asReader = new NpgsqlConnectionStringBuilder(demo.ConnectionString) { Username = "reader", Password = "reader" };

        Assert.Contains((await RunAsync(asReader.ConnectionString)).Notes, note => note.Contains("pg_read_all_stats"));
        Assert.Empty((await RunAsync(demo.ConnectionString)).Notes);
    }

    private static async Task RunManyTimesAsync(string connectionString, int times, string sql)
    {
        for (var i = 0; i < times; i++)
        {
            await PostgresFixture.ExecuteAsync(connectionString, sql);
        }
    }

    private static async Task<CheckResult> RunAsync(string connectionString)
    {
        await using var session = await ReadOnlySession.OpenAsync(connectionString);
        return await SlowQueries.RunAsync(session);
    }
}
