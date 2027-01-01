namespace PgCheckup;

/// <summary>How much the problems of a check matter.</summary>
public enum Importance
{
    Low,
    Medium,
    High,
}

/// <summary>What one check has to say.</summary>
/// <param name="Title">The name of the check.</param>
/// <param name="Importance">How much its problems matter. Empty when the check only gives information.</param>
public sealed record CheckResult(string Title, Importance? Importance)
{
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    public IReadOnlyList<Fact> Facts { get; init; } = [];

    /// <summary>What the reader must know before acting on the findings.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Why the check could not run. Empty findings then do not mean that all is well.</summary>
    public string? NotChecked { get; init; }

    public int ProblemCount => Findings.Count(finding => finding.IsProblem);

    /// <summary>The result in a few words, for the summary.</summary>
    public string Status
    {
        get
        {
            if (NotChecked is not null)
            {
                return "Not checked";
            }

            if (Importance is null)
            {
                return "Information";
            }

            var problems = ProblemCount switch
            {
                0 => "No problems",
                1 => "1 problem",
                var count => $"{count} problems",
            };
            var toKeep = Findings.Count - ProblemCount;
            return toKeep == 0 ? problems : $"{problems}, {toKeep} to keep";
        }
    }
}
