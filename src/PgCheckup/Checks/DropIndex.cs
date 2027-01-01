namespace PgCheckup.Checks;

internal static class DropIndex
{
    // PostgreSQL cannot drop an index concurrently on a partitioned table.
    public static string Sql(string index, bool isPartitioned) => isPartitioned
        ? $"""
           -- This blocks reads and writes on the table while it runs.
           drop index {index};
           """
        : $"drop index concurrently {index};";
}
