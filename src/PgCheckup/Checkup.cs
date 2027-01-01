using PgCheckup.Checks;

namespace PgCheckup;

/// <summary>Runs all checks. The report puts the most important problems first.</summary>
public static class Checkup
{
    public static async Task<List<CheckResult>> RunAsync(ReadOnlySession session) =>
    [
        await SlowQueries.RunAsync(session),
        await UnusedIndexes.RunAsync(session),
        await DuplicateIndexes.RunAsync(session),
        await ForeignKeysWithoutIndex.RunAsync(session),
        await DeadRows.RunAsync(session),
        await LargestTablesAndIndexes.RunAsync(session),
    ];
}
