using PgCheckup.Checks;

namespace PgCheckup.Tests;

public class LargestTablesAndIndexesTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Lists_tables_and_indexes_by_size()
    {
        var result = await CheckAsync(
            """
            create table a_small (id int);
            insert into a_small values (1);
            create table b_large (id int);
            insert into b_large select generate_series(1, 20000);
            create index b_large_id on b_large (id);
            """);

        Assert.Equal(["public.b_large", "public.b_large_id", "public.a_small"], result.Facts.Select(f => f.Subject));
        Assert.Equal("table", result.Facts[0].Detail);
        Assert.Equal("index on public.b_large", result.Facts[1].Detail);
        Assert.EndsWith(" kB", result.Facts[0].Size);
        Assert.True(result.Facts[0].Bytes > result.Facts[1].Bytes);
    }

    [Fact]
    public async Task Is_information_and_not_a_problem()
    {
        Assert.Empty((await CheckAsync("create table a (id int); insert into a values (1);")).Findings);
    }

    [Fact]
    public async Task Adds_up_the_partitions_of_a_table()
    {
        var result = await CheckAsync(
            """
            create table orders (id int) partition by range (id);
            create table orders_1 partition of orders for values from (0) to (20000);
            create table orders_2 partition of orders for values from (20000) to (40000);
            insert into orders select generate_series(0, 39999);
            create table b (id int);
            insert into b select generate_series(1, 30000);
            """);

        Assert.Equal(["public.orders", "public.b"], result.Facts.Select(f => f.Subject));
    }

    [Fact]
    public async Task Lists_no_more_than_ten()
    {
        var tables = Enumerable.Range(1, 12).Select(n => $"create table t{n} (id int); insert into t{n} values (1);");

        Assert.Equal(10, (await CheckAsync(string.Concat(tables))).Facts.Count);
    }

    private async Task<CheckResult> CheckAsync(string setupSql)
    {
        await using var session = await ReadOnlySession.OpenAsync(await postgres.CreateDatabaseAsync(setupSql));
        return await LargestTablesAndIndexes.RunAsync(session);
    }
}
