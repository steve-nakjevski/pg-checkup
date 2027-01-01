using System.Globalization;

namespace PgCheckup.Checks;

public static class UnusedIndexes
{
    public const string Title = "Unused indexes";

    public static async Task<CheckResult> RunAsync(ReadOnlySession session)
    {
        var lastReset = await session.QueryAsync(
            EmbeddedFile.Read("statistics_reset.sql"),
            row => row.IsDBNull(0) ? (DateTime?)null : row.GetDateTime(0));

        var findings = await session.QueryAsync(EmbeddedFile.Read("unused_indexes.sql"), row =>
        {
            var index = row.GetString(0);
            var table = row.GetString(1);
            var isPartitioned = row.GetBoolean(2);
            var size = row.GetString(3);
            var neededBy = row.IsDBNull(4) ? null : row.GetString(4);

            var problem = $"No query used this index on {table} since the statistics were last reset. "
                + $"The index size is {size}.";

            if (neededBy is not null)
            {
                return new Finding(
                    Subject: index,
                    Problem: problem,
                    Why: $"You should keep this index, because a foreign key needs it: {neededBy}. Without it, PostgreSQL "
                        + $"reads all of {table} when a row that the foreign key points to is deleted or its key changes.",
                    Sql: null);
            }

            return new Finding(
                Subject: index,
                Problem: problem,
                Why: $"PostgreSQL has to keep the index up to date when {table} changes. "
                    + "That makes writes slower and takes disk space.",
                Sql: $"""
                    -- First make sure that no replica uses this index.
                    {DropIndex.Sql(index, isPartitioned)}
                    """);
        });

        return new CheckResult(Title, Importance.Low)
        {
            Findings = findings,
            Notes =
            [
                DescribeReset(lastReset.SingleOrDefault()),
                "These numbers are from this server only. An index that looks unused here may be used on a replica.",
                "An index with an identical twin is not listed here. See the duplicate indexes.",
            ],
        };
    }

    private static string DescribeReset(DateTime? lastReset) => lastReset is { } time
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"The statistics were last reset on {time:yyyy-MM-dd} at {time:HH:mm} UTC. Use from before that is not counted.")
        : "The statistics have never been reset.";
}
