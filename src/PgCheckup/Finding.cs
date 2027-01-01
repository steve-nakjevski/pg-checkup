namespace PgCheckup;

/// <summary>One problem found in the database.</summary>
/// <param name="Subject">The table, index or query it is about.</param>
/// <param name="Problem">What is wrong.</param>
/// <param name="Why">Why it matters.</param>
/// <param name="Sql">SQL to review before running. Empty when the advice is to change nothing.</param>
public sealed record Finding(string Subject, string Problem, string Why, string? Sql)
{
    /// <summary>False when the advice is to change nothing.</summary>
    public bool IsProblem => Sql is not null;
}

/// <summary>Something good to know that is not a problem, such as the size of a table.</summary>
/// <param name="Subject">The table or index it is about.</param>
/// <param name="Detail">What kind of thing it is.</param>
/// <param name="Size">The size to show.</param>
/// <param name="Bytes">The size to compare with.</param>
public sealed record Fact(string Subject, string Detail, string Size, long Bytes);
