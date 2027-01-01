using System.Net.Sockets;
using Npgsql;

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
        string[] args, string? connectionFromEnvironment, string reportPath, TextWriter output, TextWriter error)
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
            var report = await Report.CreateAsync(session);
            await File.WriteAllTextAsync(reportPath, HtmlReport.Render(report));
            WriteSummary(output, report, Path.GetFullPath(reportPath));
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
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"Could not write the report: {exception.Message}");
            return 1;
        }
    }

    private static void WriteSummary(TextWriter output, Report report, string reportPath)
    {
        output.WriteLine(report.Headline);
        output.WriteLine();
        foreach (var result in report.Results)
        {
            output.WriteLine($"  {result.Title,-32}{result.Status}");
        }

        output.WriteLine();
        output.WriteLine("Open the report in a browser:");
        output.WriteLine($"  {reportPath}");
        output.WriteLine();
        output.WriteLine("It can contain private data, such as the text of your queries. Read it before you share it.");
    }
}
