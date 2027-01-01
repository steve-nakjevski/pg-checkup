namespace PgCheckup;

/// <summary>One problem found in the database.</summary>
/// <param name="Subject">The table, index or query it is about.</param>
/// <param name="Problem">What is wrong.</param>
/// <param name="Why">Why it matters.</param>
/// <param name="Sql">SQL to review before running. Empty when the advice is to change nothing.</param>
public sealed record Finding(string Subject, string Problem, string Why, string? Sql);

/// <summary>Something good to know that is not a problem, such as the size of a table.</summary>
public sealed record Fact(string Subject, string Detail);
