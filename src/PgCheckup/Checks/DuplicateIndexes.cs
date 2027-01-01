namespace PgCheckup.Checks;

public static class DuplicateIndexes
{
    public const string Title = "Duplicate indexes";

    public static async Task<CheckResult> RunAsync(ReadOnlySession session)
    {
        var findings = await session.QueryAsync(EmbeddedFile.Read("duplicate_indexes.sql"), row =>
        {
            var index = row.GetString(0);
            var table = row.GetString(1);
            var keptIndex = row.GetString(2);
            var isPartitioned = row.GetBoolean(3);
            var size = row.GetString(4);

            return new Finding(
                Subject: index,
                Problem: $"This index on {table} does the same job as {keptIndex}. The index size is {size}.",
                Why: $"PostgreSQL has to keep both indexes up to date when {table} changes, but one is enough.",
                Sql: $"""
                    -- Keep {keptIndex}. Drop only this one.
                    {DropIndex.Sql(index, isPartitioned)}
                    """);
        });

        return new CheckResult(Title, Importance.Medium) { Findings = findings };
    }
}
