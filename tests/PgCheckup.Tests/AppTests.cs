using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Npgsql;

namespace PgCheckup.Tests;

public class AppTests(PostgresFixture postgres)
{
    private const string PlantedProblem =
        """
        create table customers (id int primary key);
        create table orders (id int primary key, customer_id int references customers);
        """;

    [Fact]
    public async Task Writes_the_problem_the_reason_and_the_sql()
    {
        var run = await RunAsync([await postgres.CreateDatabaseAsync(PlantedProblem)]);

        Assert.Equal(0, run.ExitCode);
        Assert.Empty(run.Error);
        var section = Section(run, "Foreign keys without an index");
        Assert.Contains("public.orders (customer_id)", section);
        Assert.Contains("orders_customer_id_fkey", section);
        Assert.Contains("public.customers", section);
        Assert.Contains("create index concurrently on public.orders (customer_id);", section);
    }

    [Fact]
    public async Task Prints_a_short_summary_and_where_the_report_is()
    {
        var run = await RunAsync([await postgres.CreateDatabaseAsync(PlantedProblem)]);

        Assert.Contains("1 problem found, but 1 check could not run", run.Output);
        Assert.Matches(@"Foreign keys without an index +1 problem\r?\n", run.Output);
        Assert.Matches(@"Slow queries +Not checked\r?\n", run.Output);
        Assert.Contains(run.ReportPath, run.Output);
        Assert.Contains("private data", run.Output);
    }

    [Fact]
    public async Task Writes_all_six_checks()
    {
        var run = await RunAsync([await postgres.CreateDatabaseAsync("create table customers (id int primary key)")]);

        Assert.Equal(
            [
                "Duplicate indexes",
                "Foreign keys without an index",
                "Largest tables and indexes",
                "Slow queries",
                "Tables with many dead rows",
                "Unused indexes",
            ],
            run.Report!.QuerySelectorAll("main h2").Select(title => title.TextContent).Order());
    }

    [Fact]
    public async Task Names_the_database_but_not_the_user_or_the_password()
    {
        var connection = new NpgsqlConnectionStringBuilder(await postgres.CreateDatabaseAsync("create role hunter2 login superuser password 'hunter3'"));
        connection.Username = "hunter2";
        connection.Password = "hunter3";

        var run = await RunAsync([connection.ConnectionString]);

        Assert.Equal(0, run.ExitCode);
        var html = run.Report!.DocumentElement.OuterHtml;
        Assert.Contains(connection.Database!, html);
        Assert.DoesNotContain("hunter", html + run.Output);
    }

    [Fact]
    public async Task Replaces_the_report_of_the_last_run()
    {
        var path = NewReportPath();
        await RunAsync([await postgres.CreateDatabaseAsync(PlantedProblem)], path: path);

        var run = await RunAsync([await postgres.CreateDatabaseAsync("create table customers (id int primary key)")], path: path);

        Assert.DoesNotContain("orders", run.Report!.Body!.TextContent);
    }

    [Fact]
    public async Task Gives_a_short_error_when_it_cannot_write_the_report()
    {
        var run = await RunAsync(
            [await postgres.CreateDatabaseAsync(PlantedProblem)],
            path: Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "no-such-folder", "report.html"));

        Assert.Equal(1, run.ExitCode);
        Assert.StartsWith("Could not write the report: ", run.Error);
        Assert.DoesNotContain("   at ", run.Error);
    }

    [Fact]
    public async Task Reads_the_connection_string_from_the_environment()
    {
        var run = await RunAsync([], await postgres.CreateDatabaseAsync(PlantedProblem));

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("public.orders (customer_id)", Section(run, "Foreign keys without an index"));
    }

    [Fact]
    public async Task The_argument_wins_over_the_environment()
    {
        var run = await RunAsync(
            [await postgres.CreateDatabaseAsync(PlantedProblem)],
            "Host=localhost;Port=1;Username=nobody");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("public.orders (customer_id)", Section(run, "Foreign keys without an index"));
    }

    [Theory]
    [InlineData]
    [InlineData("")]
    [InlineData("one", "two")]
    [InlineData("--help")]
    public async Task Explains_how_to_run_it_when_the_arguments_are_wrong(params string[] args)
    {
        var run = await RunAsync(args);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("PG_CHECKUP_CONNECTION", run.Error);
        Assert.Null(run.Report);
    }

    [Theory]
    [InlineData("postgresql://me:hunter2@localhost/shop")]
    [InlineData("Host=localhost;Pasword=hunter2")]
    [InlineData("Host=localhost;Port=hunter2")]
    public async Task Does_not_repeat_a_connection_string_it_cannot_read(string connectionString)
    {
        var run = await RunAsync([connectionString]);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("PG_CHECKUP_CONNECTION", run.Error);
        Assert.Null(run.Report);
        Assert.DoesNotContain("hunter2", run.Output + run.Error);
    }

    [Theory]
    [InlineData("Host=localhost;Port=1;Username=nobody")]
    [InlineData("Host=no-such-host.invalid;Username=nobody")]
    public async Task Gives_a_short_error_when_it_cannot_connect(string connectionString)
    {
        var run = await RunAsync([connectionString]);

        Assert.Equal(1, run.ExitCode);
        Assert.StartsWith("Could not check the database: ", run.Error);
        Assert.DoesNotContain("   at ", run.Error);
        Assert.Null(run.Report);
    }

    private sealed record Run(int ExitCode, string Output, string Error, string ReportPath, IDocument? Report);

    private static string Section(Run run, string title) => run.Report!.QuerySelectorAll("main section")
        .Single(section => section.QuerySelector("h2")!.TextContent == title)
        .TextContent;

    private static string NewReportPath() => Path.Combine(Path.GetTempPath(), $"pg-checkup-test-{Guid.NewGuid()}.html");

    private static async Task<Run> RunAsync(string[] args, string? connectionFromEnvironment = null, string? path = null)
    {
        path ??= NewReportPath();
        var output = new StringWriter();
        var error = new StringWriter();
        try
        {
            var exitCode = await App.RunAsync(args, connectionFromEnvironment, path, output, error);
            var report = File.Exists(path) ? new HtmlParser().ParseDocument(await File.ReadAllTextAsync(path)) : null;
            return new Run(exitCode, output.ToString(), error.ToString(), path, report);
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(path)))
            {
                File.Delete(path);
            }
        }
    }
}
