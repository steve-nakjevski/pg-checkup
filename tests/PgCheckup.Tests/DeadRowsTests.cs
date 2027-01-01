using PgCheckup.Checks;

namespace PgCheckup.Tests;

public class DeadRowsTests(PostgresFixture postgres)
{
    // Autovacuum stays on, but it does not clean up during the test.
    private const string Carts =
        """
        create table carts (id int) with (autovacuum_vacuum_threshold = 1000000);
        insert into carts select generate_series(1, 10000);
        """;

    [Fact]
    public async Task Finds_a_table_with_many_dead_rows()
    {
        var finding = Assert.Single(await CheckAsync(Carts, "delete from carts where id <= 4000"));

        Assert.Equal("public.carts", finding.Subject);
        Assert.Contains("4,000 dead rows", finding.Problem);
        Assert.Contains("6,000 live rows", finding.Problem);
        Assert.Equal("vacuum (analyze) public.carts;", finding.Sql);
    }

    [Fact]
    public async Task Suggests_turning_autovacuum_on_when_it_is_off_for_the_table()
    {
        var finding = Assert.Single(await CheckAsync(
            Carts + "alter table carts set (autovacuum_enabled = off);", "delete from carts where id <= 4000"));

        Assert.Contains("Autovacuum is off", finding.Problem);
        Assert.Contains("alter table public.carts reset (autovacuum_enabled);", finding.Sql);
    }

    [Theory]
    [InlineData(10000, 0)]
    [InlineData(10000, 1500)] // a small share of the table
    [InlineData(500, 400)] // a large share, but too few rows to matter
    public async Task Stays_quiet_when_there_are_few_dead_rows(int rows, int deleted)
    {
        Assert.Empty(await CheckAsync(
            Carts.Replace("10000)", $"{rows})"), $"delete from carts where id <= {deleted}"));
    }

    private async Task<IReadOnlyList<Finding>> CheckAsync(string setupSql, string activity)
    {
        var connectionString = await postgres.CreateDatabaseAsync(setupSql + "select pg_stat_force_next_flush();");
        await PostgresFixture.ExecuteAsync(connectionString, activity + "; select pg_stat_force_next_flush();");

        await using var session = await ReadOnlySession.OpenAsync(connectionString);
        return (await DeadRows.RunAsync(session)).Findings;
    }
}
