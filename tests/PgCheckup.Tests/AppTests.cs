namespace PgCheckup.Tests;

public class AppTests(PostgresFixture postgres)
{
    private const string PlantedProblem =
        """
        create table customers (id int primary key);
        create table orders (id int primary key, customer_id int references customers);
        """;

    [Fact]
    public async Task Prints_the_problem_the_reason_and_the_sql()
    {
        var (exitCode, output, error) = await RunAsync([await postgres.CreateDatabaseAsync(PlantedProblem)]);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains("public.orders (customer_id)", output);
        Assert.Contains("orders_customer_id_fkey", output);
        Assert.Contains("public.customers", output);
        Assert.Contains("create index concurrently on public.orders (customer_id);", output);
    }

    [Fact]
    public async Task Says_so_when_there_is_nothing_to_report()
    {
        var (exitCode, output, _) = await RunAsync(
            [await postgres.CreateDatabaseAsync("create table customers (id int primary key)")]);

        Assert.Equal(0, exitCode);
        Assert.Contains("No problems found.", output);
    }

    [Fact]
    public async Task Reads_the_connection_string_from_the_environment()
    {
        var (exitCode, output, _) = await RunAsync([], await postgres.CreateDatabaseAsync(PlantedProblem));

        Assert.Equal(0, exitCode);
        Assert.Contains("public.orders (customer_id)", output);
    }

    [Fact]
    public async Task The_argument_wins_over_the_environment()
    {
        var (exitCode, output, _) = await RunAsync(
            [await postgres.CreateDatabaseAsync(PlantedProblem)],
            "Host=localhost;Port=1;Username=nobody");

        Assert.Equal(0, exitCode);
        Assert.Contains("public.orders (customer_id)", output);
    }

    [Theory]
    [InlineData]
    [InlineData("")]
    [InlineData("one", "two")]
    [InlineData("--help")]
    public async Task Explains_how_to_run_it_when_the_arguments_are_wrong(params string[] args)
    {
        var (exitCode, _, error) = await RunAsync(args);

        Assert.Equal(1, exitCode);
        Assert.Contains("PG_CHECKUP_CONNECTION", error);
    }

    [Theory]
    [InlineData("postgresql://me:hunter2@localhost/shop")]
    [InlineData("Host=localhost;Pasword=hunter2")]
    [InlineData("Host=localhost;Port=hunter2")]
    public async Task Does_not_repeat_a_connection_string_it_cannot_read(string connectionString)
    {
        var (exitCode, output, error) = await RunAsync([connectionString]);

        Assert.Equal(1, exitCode);
        Assert.Contains("PG_CHECKUP_CONNECTION", error);
        Assert.DoesNotContain("hunter2", output + error);
    }

    [Theory]
    [InlineData("Host=localhost;Port=1;Username=nobody")]
    [InlineData("Host=no-such-host.invalid;Username=nobody")]
    public async Task Gives_a_short_error_when_it_cannot_connect(string connectionString)
    {
        var (exitCode, _, error) = await RunAsync([connectionString]);

        Assert.Equal(1, exitCode);
        Assert.StartsWith("Could not check the database: ", error);
        Assert.DoesNotContain("   at ", error);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(
        string[] args, string? connectionFromEnvironment = null)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = await App.RunAsync(args, connectionFromEnvironment, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }
}
