namespace PgCheckup.Checks;

public static class ForeignKeysWithoutIndex
{
    public const string Title = "Foreign keys without an index";

    public static async Task<CheckResult> RunAsync(ReadOnlySession session)
    {
        var findings = await session.QueryAsync(EmbeddedFile.Read("foreign_keys_without_index.sql"), row =>
        {
            var table = row.GetString(0);
            var constraint = row.GetString(1);
            var columns = row.GetString(2);
            var referencedTable = row.GetString(3);
            var isPartitioned = row.GetBoolean(4);
            var size = row.GetString(5);

            // PostgreSQL cannot build an index concurrently on a partitioned table.
            var sql = isPartitioned
                ? $"""
                   -- This blocks writes to the table while it runs.
                   create index on {table} ({columns});
                   """
                : $"create index concurrently on {table} ({columns});";

            return new Finding(
                Subject: $"{table} ({columns})",
                Problem: $"The foreign key {constraint} has no index on its columns. The table size is {size}.",
                Why: $"When a row in {referencedTable} is deleted or its key changes, PostgreSQL reads all of {table} "
                    + "to look for matching rows. Joins between the two tables can be slow too.",
                Sql: sql);
        });

        return new CheckResult(Title, Importance.High) { Findings = findings };
    }
}
