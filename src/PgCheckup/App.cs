using System.Net.Sockets;
using Npgsql;
using PgCheckup.Checks;

namespace PgCheckup;

public static class App
{
    private const string Usage =
        """
        Usage: pg-checkup "Host=localhost;Database=shop;Username=me;Password=..."

        You can also put the connection string in the PG_CHECKUP_CONNECTION
        environment variable and run pg-checkup without an argument.
        """;

    /// <summary>Runs the checks. Returns 0 when they ran, with or without findings, and 1 when they could not.</summary>
    public static async Task<int> RunAsync(
        string[] args, string? connectionFromEnvironment, TextWriter output, TextWriter error)
    {
        var connectionString = args.Length == 0 ? connectionFromEnvironment : args[0];
        if (args.Length > 1 || string.IsNullOrWhiteSpace(connectionString))
        {
            error.WriteLine(Usage);
            return 1;
        }

        try
        {
            await using var session = await ReadOnlySession.OpenAsync(connectionString);
            var findings = await ForeignKeysWithoutIndex.RunAsync(session);
            ConsoleReport.Write(output, ForeignKeysWithoutIndex.Title, findings);
            return 0;
        }
        catch (ArgumentException)
        {
            // Npgsql could not read the connection string. Its message can contain
            // parts of it, such as a password, so do not print that message.
            error.WriteLine("The connection string is not valid.");
            error.WriteLine();
            error.WriteLine(Usage);
            return 1;
        }
        catch (Exception exception) when (exception is NpgsqlException or SocketException or TimeoutException)
        {
            error.WriteLine($"Could not check the database: {exception.Message}");
            return 1;
        }
    }
}
