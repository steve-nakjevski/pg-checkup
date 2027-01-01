using PgCheckup.Checks;

namespace PgCheckup.Tests;

public class ForeignKeysWithoutIndexTests(PostgresFixture postgres)
{
    private const string Customers = "create table customers (id int primary key);";

    private const string OrderLines =
        """
        create table orders (shop_id int, number int, primary key (shop_id, number));
        create table order_lines (
            id int primary key,
            shop_id int,
            order_number int,
            foreign key (shop_id, order_number) references orders (shop_id, number));
        """;

    [Fact]
    public async Task Finds_a_foreign_key_without_an_index()
    {
        var finding = Assert.Single(await CheckAsync(
            Customers + "create table orders (id int primary key, customer_id int references customers);"));

        Assert.Equal("public.orders (customer_id)", finding.Subject);
        Assert.Contains("orders_customer_id_fkey", finding.Problem);
        Assert.Contains("public.customers", finding.Why);
        Assert.Equal("create index concurrently on public.orders (customer_id);", finding.Sql);
    }

    [Theory]
    [InlineData("create index on orders (customer_id)")]
    [InlineData("create index on orders (customer_id, id)")]
    [InlineData("create index on orders using hash (customer_id)")]
    [InlineData("create index on orders (customer_id) where customer_id is not null")]
    public async Task Stays_quiet_when_an_index_covers_the_foreign_key(string index)
    {
        Assert.Empty(await CheckAsync(
            Customers + "create table orders (id int primary key, customer_id int references customers);" + index));
    }

    [Theory]
    [InlineData("create index on orders (id, customer_id)")]
    [InlineData("create index on orders (id) include (customer_id)")]
    [InlineData("create index on orders (customer_id) where id > 100")]
    [InlineData("create index on orders using brin (customer_id)")]
    public async Task Reports_when_the_index_cannot_serve_the_foreign_key(string index)
    {
        Assert.Single(await CheckAsync(
            Customers + "create table orders (id int primary key, customer_id int references customers);" + index));
    }

    [Fact]
    public async Task Reports_when_the_only_index_is_invalid()
    {
        // A failed "create index concurrently" leaves an invalid index behind.
        Assert.Single(await CheckAsync(
            Customers +
            """
            create table orders (id int primary key, customer_id int references customers);
            create index orders_customer_id_idx on orders (customer_id);
            update pg_index set indisvalid = false where indexrelid = 'orders_customer_id_idx'::regclass;
            """));
    }

    [Theory]
    [InlineData("create index on order_lines (shop_id, order_number)")]
    [InlineData("create index on order_lines (order_number, shop_id)")]
    public async Task Accepts_the_columns_of_a_composite_key_in_any_order(string index)
    {
        Assert.Empty(await CheckAsync(OrderLines + index));
    }

    [Fact]
    public async Task Reports_a_composite_key_when_only_part_of_it_is_indexed()
    {
        var finding = Assert.Single(await CheckAsync(OrderLines + "create index on order_lines (shop_id)"));

        Assert.Equal("create index concurrently on public.order_lines (shop_id, order_number);", finding.Sql);
    }

    [Fact]
    public async Task Quotes_names_that_need_it()
    {
        var finding = Assert.Single(await CheckAsync(
            Customers +
            """
            create schema "Sales";
            create table "Sales"."Order" (id int primary key, "customer Id" int references customers);
            """));

        Assert.Equal("create index concurrently on \"Sales\".\"Order\" (\"customer Id\");", finding.Sql);
    }

    [Fact]
    public async Task Reports_a_partitioned_table_once_with_sql_that_it_accepts()
    {
        var connectionString = await postgres.CreateDatabaseAsync(
            Customers +
            """
            create table orders (id int, customer_id int references customers) partition by range (id);
            create table orders_1 partition of orders for values from (0) to (100);
            create table orders_2 partition of orders for values from (100) to (200);
            """);

        var finding = Assert.Single(await RunAsync(connectionString));
        Assert.StartsWith("public.orders ", finding.Subject);

        await PostgresFixture.ExecuteAsync(connectionString, finding.Sql!);
        Assert.Empty(await RunAsync(connectionString));
    }

    [Fact]
    public async Task Lists_the_largest_table_first()
    {
        var findings = await CheckAsync(
            Customers +
            """
            insert into customers values (1);
            create table a_small (customer_id int references customers);
            create table b_large (customer_id int references customers);
            insert into b_large select 1 from generate_series(1, 1000);
            """);

        Assert.Equal(["public.b_large (customer_id)", "public.a_small (customer_id)"], findings.Select(f => f.Subject));
    }

    private async Task<IReadOnlyList<Finding>> CheckAsync(string setupSql) =>
        await RunAsync(await postgres.CreateDatabaseAsync(setupSql));

    private static async Task<IReadOnlyList<Finding>> RunAsync(string connectionString)
    {
        await using var session = await ReadOnlySession.OpenAsync(connectionString);
        return (await ForeignKeysWithoutIndex.RunAsync(session)).Findings;
    }
}
