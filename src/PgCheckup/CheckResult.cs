namespace PgCheckup;

/// <summary>What one check has to say.</summary>
public sealed record CheckResult(string Title)
{
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    public IReadOnlyList<Fact> Facts { get; init; } = [];

    /// <summary>What the reader must know before acting on the findings.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Why the check could not run. Empty findings then do not mean that all is well.</summary>
    public string? NotChecked { get; init; }
}
