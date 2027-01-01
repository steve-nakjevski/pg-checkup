using System.Text.RegularExpressions;

namespace PgCheckup.Checks;

public static class SlowQueries
{
    public const string Title = "Slow queries";

    private const int LongestSubject = 100;

    public static async Task<CheckResult> RunAsync(ReadOnlySession session)
    {
        var (isLoaded, isCreated, seesAllQueries) = (await session.QueryAsync(
            EmbeddedFile.Read("query_statistics.sql"),
            row => (row.GetBoolean(0), row.GetBoolean(1), row.GetBoolean(2)))).Single();

        if (!isLoaded)
        {
            return new CheckResult(Title, Importance.High)
            {
                NotChecked = "PostgreSQL does not record query times, because pg_stat_statements is off. To turn it on, "
                    + "add pg_stat_statements to shared_preload_libraries, restart PostgreSQL, "
                    + "and run \"create extension if not exists pg_stat_statements;\" in this database.",
            };
        }

        if (!isCreated)
        {
            return new CheckResult(Title, Importance.High)
            {
                NotChecked = "The server records query times, but this database cannot show them yet. "
                    + "Run \"create extension pg_stat_statements;\" in it.",
            };
        }

        var findings = await session.QueryAsync(EmbeddedFile.Read("slow_queries.sql"), row =>
        {
            var query = row.GetString(0);
            var calls = row.GetString(1);
            var averageMilliseconds = row.GetString(2);
            var totalSeconds = row.GetString(3);

            return new Finding(
                Subject: OnOneLine(query),
                Problem: $"This query ran {calls} times and took {averageMilliseconds} ms on average, "
                    + $"{totalSeconds} seconds in total.",
                Why: "Users wait for a slow query, and it keeps the server busy. Often an index or a small change helps.",
                // The semicolon is on its own line, because the query can end with a comment.
                Sql: $"""
                    -- This shows how PostgreSQL would run the query. It does not run it.
                    -- Use psql. Some other tools do not accept $1 in a query.
                    -- Before PostgreSQL 16, leave out (generic_plan) and replace $1, $2 and so on with real values.
                    explain (generic_plan)
                    {query}
                    ;
                    """);
        });

        return new CheckResult(Title, Importance.High)
        {
            Findings = findings,
            Notes = seesAllQueries
                ? []
                : ["This user sees only its own queries. To see all, use a user with the role pg_read_all_stats."],
        };
    }

    private static string OnOneLine(string query)
    {
        var line = Regex.Replace(query, @"\s+", " ").Trim();
        return line.Length <= LongestSubject ? line : line[..LongestSubject].TrimEnd() + "...";
    }
}
