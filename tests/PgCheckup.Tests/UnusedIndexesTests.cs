using PgCheckup.Checks;

namespace PgCheckup.Tests;

public class UnusedIndexesTests(PostgresFixture postgres)
{
    private const string Orders = "create table orders (id int primary key, status text);";

    [Fact]
    public async Task Finds_an_index_that_no_query_used()
    {
        var finding = Assert.Single((await CheckAsync(Orders + "create index orders_status on orders (status);")).Findings);

        Assert.Equal("public.orders_status", finding.Subject);
        Assert.Contains("public.orders", finding.Problem);
        Assert.EndsWith("drop index concurrently public.orders_status;", finding.Sql);
    }

    [Fact]
    public async Task Stays_quiet_when_a_query_used_the_index()
    {
        Assert.Empty((await CheckAsync(
            Orders +
            """
            create index orders_status on orders (status);
            set enable_seqscan = off;
            select * from orders where status = 'new';
            select pg_stat_force_next_flush();
            """)).Findings);
    }

    [Theory]
    [InlineData("create unique index on orders (status)")]
    [InlineData("alter table orders add unique (status)")]
    [InlineData("alter table orders add exclude using btree (status with =)")]
    public async Task Never_suggests_dropping_an_index_that_enforces_a_rule(string index)
    {
        Assert.Empty((await CheckAsync(Orders + index)).Findings);
    }

    [Theory]
    [InlineData("create index on orders (status); create index on orders (status)")]
    [InlineData("create unique index on orders (status); create index on orders (status)")]
    public async Task Leaves_an_index_with_an_identical_twin_to_the_duplicate_check(string indexes)
    {
        Assert.Empty((await CheckAsync(Orders + indexes)).Findings);
    }

    [Fact]
    public async Task Warns_about_replicas()
    {
        Assert.Contains((await CheckAsync(Orders)).Notes, note => note.Contains("replica"));
    }

    [Fact]
    public async Task Says_when_the_statistics_were_last_reset()
    {
        var connectionString = await postgres.CreateDatabaseAsync(Orders);
        Assert.Contains((await RunAsync(connectionString)).Notes, note => note.Contains("never been reset"));

        await PostgresFixture.ExecuteAsync(connectionString, "select pg_stat_reset()");

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains((await RunAsync(connectionString)).Notes, note => note.Contains($"last reset on {today}"));
    }

    [Fact]
    public async Task Reports_a_partitioned_index_once_with_sql_that_it_accepts()
    {
        var connectionString = await postgres.CreateDatabaseAsync(
            """
            create table orders (id int, status text) partition by range (id);
            create table orders_1 partition of orders for values from (0) to (100);
            create table orders_2 partition of orders for values from (100) to (200);
            create index orders_status on orders (status);
            """);

        var finding = Assert.Single((await RunAsync(connectionString)).Findings);
        Assert.Equal("public.orders_status", finding.Subject);

        await PostgresFixture.ExecuteAsync(connectionString, finding.Sql);
        Assert.Empty((await RunAsync(connectionString)).Findings);
    }

    [Fact]
    public async Task Counts_the_use_of_one_partition_as_use_of_the_whole_index()
    {
        Assert.Empty((await CheckAsync(
            """
            create table orders (id int, status text) partition by range (id);
            create table orders_1 partition of orders for values from (0) to (100);
            create table orders_2 partition of orders for values from (100) to (200);
            create index orders_status on orders (status);
            set enable_seqscan = off;
            select * from orders_1 where status = 'new';
            select pg_stat_force_next_flush();
            """)).Findings);
    }

    [Fact]
    public async Task Lists_the_largest_index_first()
    {
        var findings = (await CheckAsync(
            """
            create table a_small (id int);
            create index a_small_id on a_small (id);
            create table b_large (id int);
            create index b_large_id on b_large (id);
            insert into b_large select generate_series(1, 5000);
            """)).Findings;

        Assert.Equal(["public.b_large_id", "public.a_small_id"], findings.Select(f => f.Subject));
    }

    private async Task<CheckResult> CheckAsync(string setupSql) =>
        await RunAsync(await postgres.CreateDatabaseAsync(setupSql));

    private static async Task<CheckResult> RunAsync(string connectionString)
    {
        await using var session = await ReadOnlySession.OpenAsync(connectionString);
        return await UnusedIndexes.RunAsync(session);
    }
}
