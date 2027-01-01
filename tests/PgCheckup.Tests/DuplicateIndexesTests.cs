using PgCheckup.Checks;

namespace PgCheckup.Tests;

public class DuplicateIndexesTests(PostgresFixture postgres)
{
    private const string Products = "create table products (id int primary key, category text, price int);";

    [Theory]
    [InlineData("(category)")]
    [InlineData("(category, price desc)")]
    [InlineData("(lower(category))")]
    [InlineData("(category) include (price)")]
    [InlineData("(category) where price > 10")]
    [InlineData("using hash (category)")]
    public async Task Finds_two_indexes_that_do_the_same_job(string definition)
    {
        var finding = Assert.Single(await CheckAsync(
            Products + $"create index a on products {definition}; create index b on products {definition};"));

        Assert.Equal("public.b", finding.Subject);
        Assert.Contains("public.a", finding.Problem);
        Assert.EndsWith("drop index concurrently public.b;", finding.Sql);
    }

    [Theory]
    [InlineData("(category)", "(price)")]
    [InlineData("(category)", "(category, price)")]
    [InlineData("(category, price)", "(price, category)")]
    [InlineData("(category, price)", "(category) include (price)")]
    [InlineData("(category, price)", "(category, price desc)")]
    [InlineData("(category)", "(category) where price > 10")]
    [InlineData("(category)", "(category text_pattern_ops)")]
    [InlineData("(category)", "(category collate \"C\")")]
    [InlineData("(category)", "(lower(category))")]
    [InlineData("(category)", "using hash (category)")]
    public async Task Stays_quiet_when_the_indexes_differ(string first, string second)
    {
        Assert.Empty(await CheckAsync(
            Products + $"create index on products {first}; create index on products {second};"));
    }

    [Theory]
    [InlineData("a", "b")]
    [InlineData("b", "a")]
    public async Task Keeps_the_index_that_queries_use(string used, string unused)
    {
        var finding = Assert.Single(await CheckAsync(
            Products +
            $"""
            create index {used} on products (category);
            set enable_seqscan = off;
            select * from products where category = 'toys';
            select pg_stat_force_next_flush();
            create index {unused} on products (category);
            """));

        Assert.Equal($"public.{unused}", finding.Subject);
        Assert.Contains($"Keep public.{used}", finding.Sql);
    }

    [Theory]
    [InlineData("create unique index z on products (category)")]
    [InlineData("alter table products add constraint z unique (category)")]
    public async Task Keeps_the_unique_index_even_when_queries_use_the_other_one(string uniqueIndex)
    {
        var finding = Assert.Single(await CheckAsync(
            Products +
            $"""
            create index a on products (category);
            set enable_seqscan = off;
            select * from products where category = 'toys';
            select pg_stat_force_next_flush();
            {uniqueIndex};
            """));

        Assert.Equal("public.a", finding.Subject);
        Assert.Contains("Keep public.z", finding.Sql);
    }

    [Fact]
    public async Task Never_suggests_dropping_a_primary_key_or_unique_index()
    {
        Assert.Empty(await CheckAsync(Products + "create unique index on products (id);"));
    }

    [Fact]
    public async Task Keeps_one_of_three()
    {
        var findings = await CheckAsync(
            Products +
            """
            create index a on products (category);
            create index b on products (category);
            create index c on products (category);
            """);

        Assert.Equal(["public.b", "public.c"], findings.Select(f => f.Subject));
        Assert.All(findings, finding => Assert.Contains("Keep public.a", finding.Sql));
    }

    [Fact]
    public async Task Does_not_count_an_invalid_index()
    {
        // A failed "create index concurrently" leaves an invalid index behind. It cannot replace the other one.
        Assert.Empty(await CheckAsync(
            Products +
            """
            create index a on products (category);
            create index b on products (category);
            update pg_index set indisvalid = false where indexrelid = 'a'::regclass;
            """));
    }

    [Fact]
    public async Task Reports_a_partitioned_index_once_with_sql_that_it_accepts()
    {
        var connectionString = await postgres.CreateDatabaseAsync(
            """
            create table orders (id int, status text) partition by range (id);
            create table orders_1 partition of orders for values from (0) to (100);
            create table orders_2 partition of orders for values from (100) to (200);
            create index a on orders (status);
            create index b on orders (status);
            """);

        var finding = Assert.Single(await RunAsync(connectionString));
        Assert.Equal("public.b", finding.Subject);

        await PostgresFixture.ExecuteAsync(connectionString, finding.Sql!);
        Assert.Empty(await RunAsync(connectionString));
    }

    [Fact]
    public async Task Quotes_names_that_need_it()
    {
        var finding = Assert.Single(await CheckAsync(
            """
            create schema "Shop";
            create table "Shop"."Products" (category text);
            create index "Category A" on "Shop"."Products" (category);
            create index "Category B" on "Shop"."Products" (category);
            """));

        Assert.EndsWith("drop index concurrently \"Shop\".\"Category B\";", finding.Sql);
    }

    private async Task<IReadOnlyList<Finding>> CheckAsync(string setupSql) =>
        await RunAsync(await postgres.CreateDatabaseAsync(setupSql));

    private static async Task<IReadOnlyList<Finding>> RunAsync(string connectionString)
    {
        await using var session = await ReadOnlySession.OpenAsync(connectionString);
        return (await DuplicateIndexes.RunAsync(session)).Findings;
    }
}
