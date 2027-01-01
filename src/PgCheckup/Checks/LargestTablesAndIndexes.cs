namespace PgCheckup.Checks;

public static class LargestTablesAndIndexes
{
    public const string Title = "Largest tables and indexes";

    public static async Task<CheckResult> RunAsync(ReadOnlySession session)
    {
        var facts = await session.QueryAsync(SqlFile.Read("largest_tables_and_indexes.sql"), row =>
        {
            var name = row.GetString(0);
            var tableOfIndex = row.IsDBNull(1) ? null : row.GetString(1);
            var isMaterializedView = row.GetBoolean(2);
            var size = row.GetString(3);

            var kind = tableOfIndex is not null ? $"index on {tableOfIndex}"
                : isMaterializedView ? "materialized view"
                : "table";
            return new Fact(name, $"{kind}, {size}");
        });

        return new CheckResult(Title)
        {
            Facts = facts,
            Notes = ["This is information, not a problem. The size of a table does not include its indexes."],
        };
    }
}
