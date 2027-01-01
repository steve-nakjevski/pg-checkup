using Npgsql;
using PgCheckup.Checks;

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

        await RunAllSqlAsync(connectionString);

        Assert.Equal([kept, "products_pkey"], await IndexesAsync(connectionString, "products"));
    }

    private const string Orders =
        """
        create table customers (id int primary key);
        create table shops (id int, customer_id int, primary key (id, customer_id));
        create table orders (
            id int primary key,
            shop_id int,
            customer_id int references customers,
            foreign key (shop_id, customer_id) references shops (id, customer_id));
        create index for_shops on orders (shop_id, customer_id);
        """;

    private const string PartitionedOrders =
        """
        create table customers (id int primary key);
        create table orders (id int, customer_id int) partition by range (id);
        create table orders_1 partition of orders for values from (0) to (100);
        create table orders_2 partition of orders for values from (100) to (200);
        """;

    [Theory]
    [InlineData(Orders + "create index a on orders (customer_id);")]
    [InlineData(Orders + "create index a on orders (customer_id); create index b on orders (customer_id, id);")]
    [InlineData(Orders + "create index a on orders (customer_id); create index b on orders using hash (customer_id);")]
    [InlineData(Orders + "create index a on orders (customer_id) where customer_id is not null; create index b on orders (customer_id);")]
    // Identical twins, next to a third index that is different.
    [InlineData(Orders + "create index a on orders (customer_id); create index b on orders (customer_id); create index c on orders (customer_id, id);")]
    // One index serves both foreign keys.
    [InlineData(Orders + "create index a on orders (customer_id, shop_id); create index b on orders (customer_id);")]
    [InlineData(PartitionedOrders +
        """
        alter table orders add foreign key (customer_id) references customers;
        create index a on orders (customer_id);
        create index b on orders (customer_id, id);
        """)]
    // Only one partition has the foreign key. The index on the parent table serves it.
    [InlineData(PartitionedOrders +
        """
        alter table orders_1 add foreign key (customer_id) references customers;
        create index a on orders (customer_id);
        create index b on orders_1 (customer_id, id);
        """)]
    public async Task Running_all_the_sql_never_leaves_a_foreign_key_without_an_index(string setupSql)
    {
        var connectionString = await postgres.CreateDatabaseAsync(setupSql);
        Assert.Empty(await ForeignKeysWithoutIndexAsync(connectionString));

        // Follow the next reports too. Each one sees what the one before it left.
        for (var report = 1; report <= 3; report++)
        {
            await RunAllSqlAsync(connectionString);
            Assert.Empty(await ForeignKeysWithoutIndexAsync(connectionString));
        }
    }

    [Fact]
    public async Task Keeps_one_of_two_identical_indexes_when_one_belongs_to_a_partitioned_index()
    {
        var connectionString = await postgres.CreateDatabaseAsync(
            PartitionedOrders +
            """
            create index everywhere on orders (customer_id);
            create index only_here on orders_1 (customer_id);
            """);

        await RunAllSqlAsync(connectionString);

        Assert.Equal(["orders_1_customer_id_idx"], await IndexesAsync(connectionString, "orders_1"));
    }

    private static async Task RunAllSqlAsync(string connectionString)
    {
        // Close the report session first, so that it does not hold up "drop index concurrently".
        List<string> allSql;
        await using (var session = await ReadOnlySession.OpenAsync(connectionString))
        {
            allSql = [.. (await Checkup.RunAsync(session))
                .SelectMany(result => result.Findings)
                .Select(finding => finding.Sql)
                .OfType<string>()];
        }

        foreach (var sql in allSql)
        {
            await PostgresFixture.ExecuteAsync(connectionString, sql);
        }
    }

    private static async Task<IReadOnlyList<Finding>> ForeignKeysWithoutIndexAsync(string connectionString)
    {
        await using var session = await ReadOnlySession.OpenAsync(connectionString);
        return (await ForeignKeysWithoutIndex.RunAsync(session)).Findings;
    }

    private static async Task<string[]> IndexesAsync(string connectionString, string table)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            $"select array_agg(indexname::text order by indexname) from pg_indexes where tablename = '{table}'", connection);
        return (string[])(await command.ExecuteScalarAsync())!;
    }
}
