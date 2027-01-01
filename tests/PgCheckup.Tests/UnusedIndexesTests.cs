using PgCheckup.Checks;

namespace PgCheckup.Tests;

public class UnusedIndexesTests(PostgresFixture postgres)
{
    private const string Orders = "create table orders (id int primary key, status text);";

    private const string OrdersOfCustomers =
        """
        create table customers (id int primary key);
        create table orders (id int primary key, customer_id int references customers);
        """;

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
    public async Task Lists_an_index_that_a_foreign_key_needs_but_says_to_keep_it()
    {
        var finding = Assert.Single((await CheckAsync(
            OrdersOfCustomers + "create index orders_customer on orders (customer_id);")).Findings);

        Assert.Equal("public.orders_customer", finding.Subject);
        Assert.Contains("orders_customer_id_fkey", finding.Why);
        Assert.Contains("keep", finding.Why);
        Assert.Null(finding.Sql);
    }

    [Fact]
    public async Task Names_a_foreign_key_to_a_partitioned_table_once()
    {
        // PostgreSQL makes a hidden copy of the foreign key for each partition.
        var finding = Assert.Single((await CheckAsync(
            """
            create table customers (id int primary key) partition by range (id);
            create table customers_1 partition of customers for values from (0) to (100);
            create table customers_2 partition of customers for values from (100) to (200);
            create table orders (id int primary key, customer_id int references customers);
            create index on orders (customer_id);
            """)).Findings);

        Assert.Contains("needs it: orders_customer_id_fkey.", finding.Why);
        Assert.Null(finding.Sql);
    }

    [Theory]
    [InlineData("create index a on orders (id, customer_id)")] // cannot serve the foreign key
    [InlineData("create index a on orders (customer_id); create unique index on orders (customer_id, id)")]
    [InlineData(
        """
        create index b on orders (customer_id, id);
        set enable_seqscan = off;
        select * from orders where customer_id = 1;
        select pg_stat_force_next_flush();
        create index a on orders (customer_id)
        """)]
    public async Task Suggests_dropping_an_index_that_the_foreign_key_can_do_without(string indexes)
    {
        var finding = Assert.Single((await CheckAsync(OrdersOfCustomers + indexes)).Findings);

        Assert.EndsWith("drop index concurrently public.a;", finding.Sql);
    }

    [Fact]
    public async Task Keeps_the_smallest_when_only_unused_indexes_serve_a_foreign_key()
    {
        var findings = (await CheckAsync(
            OrdersOfCustomers +
            """
            insert into customers select generate_series(1, 5000);
            insert into orders select n, n from generate_series(1, 5000) n;
            create index a_large on orders (customer_id, id, (repeat('x', 50)));
            create index b_small on orders (customer_id);
            """)).Findings;

        Assert.Equal(["public.a_large", "public.b_small"], findings.Select(f => f.Subject));
        Assert.EndsWith("drop index concurrently public.a_large;", findings[0].Sql);
        Assert.Null(findings[1].Sql);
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

        await PostgresFixture.ExecuteAsync(connectionString, finding.Sql!);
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
