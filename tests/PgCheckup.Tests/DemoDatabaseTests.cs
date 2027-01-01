using DotNet.Testcontainers.Builders;
using Npgsql;
using PgCheckup.Checks;
using Testcontainers.PostgreSql;

namespace PgCheckup.Tests;

/// <summary>Starts a server with the setup scripts from the demo folder.</summary>
public sealed class DemoDatabase : IAsyncLifetime
{
    // Keep the image and the server settings the same as in compose.yaml.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("shop")
        .WithTmpfsMount("/var/lib/postgresql")
        .WithResourceMapping(
            DirectoryPath.Of(Path.Combine(AppContext.BaseDirectory, "demo")),
            DirectoryPath.Of("/docker-entrypoint-initdb.d"))
        .WithCommand("-c", "shared_preload_libraries=pg_stat_statements")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    /// <summary>Creates an empty database on the demo server and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync(string name)
    {
        await PostgresFixture.ExecuteAsync(ConnectionString, $"create database {name}");
        return new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name }.ConnectionString;
    }

    /// <summary>Runs SQL the way a person would, and returns the errors.</summary>
    public async Task<string> RunInPsqlAsync(string sql) => (await _container.ExecScriptAsync(sql)).Stderr;
}

/// <summary>Makes sure the demo has the problems it promises, and healthy tables next to them.</summary>
public class DemoDatabaseTests(DemoDatabase demo) : IClassFixture<DemoDatabase>
{
    [Fact]
    public async Task Has_one_foreign_key_without_an_index()
    {
        await using var session = await ReadOnlySession.OpenAsync(demo.ConnectionString);

        var finding = Assert.Single((await ForeignKeysWithoutIndex.RunAsync(session)).Findings);

        Assert.Equal("public.order_items (order_id)", finding.Subject);
    }

    [Fact]
    public async Task Has_a_slow_query_next_to_fast_ones()
    {
        var slowest = await QueryAsync(
            """
            select query from pg_stat_statements
            where dbid = (select oid from pg_database where datname = current_database())
            order by mean_exec_time desc
            """);

        Assert.Contains("page_views", slowest[0]);
        Assert.Contains(slowest, query => query.Contains("from customers"));
    }

    [Fact]
    public async Task Has_unused_indexes_and_one_of_them_is_unique()
    {
        var unused = await QueryAsync(
            """
            select s.indexrelname::text
            from pg_stat_user_indexes s
            join pg_index i using (indexrelid)
            where s.idx_scan = 0 and not i.indisprimary
            """);

        // PostgreSQL uses only one of the two duplicate indexes, so the other one is unused too.
        Assert.Equal(3, unused.Count);
        Assert.Contains("orders_status_idx", unused);
        Assert.Contains("products_barcode_key", unused);
        Assert.Single(unused, name => name is "products_category_idx" or "products_by_category");
    }

    [Fact]
    public async Task Knows_when_the_statistics_were_last_reset()
    {
        Assert.Single(await QueryAsync(
            "select stats_reset::text from pg_stat_database where datname = current_database() and stats_reset is not null"));
    }

    [Fact]
    public async Task Has_two_indexes_on_the_same_column()
    {
        Assert.Equal("products_by_category, products_category_idx", Assert.Single(await QueryAsync(
            """
            select string_agg(indexrelid::regclass::text, ', ' order by indexrelid::regclass::text)
            from pg_index
            where indrelid in (select relid from pg_stat_user_tables)
            group by indrelid, indkey::text, indclass::text
            having count(*) > 1
            """)));
    }

    [Fact]
    public async Task Has_one_table_with_many_dead_rows()
    {
        Assert.Equal("carts", Assert.Single(await QueryAsync(
            "select relname::text from pg_stat_user_tables where n_dead_tup > 0.1 * n_live_tup")));
    }

    [Fact]
    public async Task Has_one_table_much_larger_than_the_rest()
    {
        var sizes = await QueryAsync(
            """
            select relname || ' ' || (pg_total_relation_size(relid) > 2 * lead(pg_total_relation_size(relid), 1, 0::bigint)
                over (order by pg_total_relation_size(relid) desc))
            from pg_stat_user_tables
            order by pg_total_relation_size(relid) desc
            """);

        Assert.Equal("page_views true", sizes[0]);
    }

    [Fact]
    public async Task The_report_finds_every_planted_problem()
    {
        await using var session = await ReadOnlySession.OpenAsync(demo.ConnectionString);

        var results = (await Checkup.RunAsync(session)).ToDictionary(result => result.Title);

        var slow = results[SlowQueries.Title].Findings;
        Assert.Contains(slow, finding => finding.Subject.Contains("page_views"));
        Assert.DoesNotContain(slow, finding => finding.Subject.Contains("from customers"));
        Assert.Equal(["public.orders_status_idx"], Subjects(results[UnusedIndexes.Title]));
        Assert.Single(results[DuplicateIndexes.Title].Findings);
        Assert.Equal(["public.order_items (order_id)"], Subjects(results[ForeignKeysWithoutIndex.Title]));
        Assert.Equal(["public.carts"], Subjects(results[DeadRows.Title]));
        Assert.Equal("public.page_views", results[LargestTablesAndIndexes.Title].Facts[0].Subject);
    }

    [Fact]
    public async Task The_report_suggests_dropping_only_the_unused_one_of_the_two_identical_indexes()
    {
        var unused = Assert.Single(await QueryAsync(
            """
            select indexrelname::text from pg_stat_user_indexes
            where idx_scan = 0 and indexrelname in ('products_category_idx', 'products_by_category')
            """));
        await using var session = await ReadOnlySession.OpenAsync(demo.ConnectionString);

        var drops = (await Checkup.RunAsync(session))
            .SelectMany(result => result.Findings)
            .SelectMany(finding => finding.Sql?.Split('\n') ?? [])
            .Where(line => line.StartsWith("drop index") && line.Contains("category"));

        Assert.Equal($"drop index concurrently public.{unused};", Assert.Single(drops));
    }

    private static IEnumerable<string> Subjects(CheckResult result) => result.Findings.Select(finding => finding.Subject);

    private async Task<List<string>> QueryAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(demo.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();

        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }
}
