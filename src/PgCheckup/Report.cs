namespace PgCheckup;

/// <summary>Everything the report shows.</summary>
public sealed record Report
{
    public Report(string database, string postgresVersion, DateTime createdAt, IEnumerable<CheckResult> results)
    {
        Database = database;
        PostgresVersion = postgresVersion;
        CreatedAt = createdAt;
        Results = [.. results.OrderBy(Rank)];
    }

    public string Database { get; }

    public string PostgresVersion { get; }

    /// <summary>In UTC.</summary>
    public DateTime CreatedAt { get; }

    /// <summary>The checks with the most important problems come first.</summary>
    public IReadOnlyList<CheckResult> Results { get; }

    /// <summary>The result of all checks in one line.</summary>
    public string Headline
    {
        get
        {
            var problems = Results.Sum(result => result.ProblemCount) switch
            {
                0 => "No problems found",
                1 => "1 problem found",
                var count => $"{count} problems found",
            };
            return Results.Count(result => result.NotChecked is not null) switch
            {
                0 => problems,
                1 => $"{problems}, but 1 check could not run",
                var count => $"{problems}, but {count} checks could not run",
            };
        }
    }

    public static async Task<Report> CreateAsync(ReadOnlySession session)
    {
        // Some packages add their own name after the version number.
        var (database, version) = (await session.QueryAsync(
            "select current_database()::text, split_part(current_setting('server_version'), ' ', 1)",
            row => (row.GetString(0), row.GetString(1)))).Single();

        return new Report(database, version, DateTime.UtcNow, await Checkup.RunAsync(session));
    }

    private static int Rank(CheckResult result) => result switch
    {
        { ProblemCount: > 0, Importance: Importance.High } => 0,
        { ProblemCount: > 0, Importance: Importance.Medium } => 1,
        { ProblemCount: > 0 } => 2,
        { NotChecked: not null } => 3,
        { Findings.Count: > 0 } => 4,
        { Importance: not null } => 5,
        _ => 6,
    };
}
