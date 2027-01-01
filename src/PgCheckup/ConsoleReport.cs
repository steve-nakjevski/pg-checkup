namespace PgCheckup;

/// <summary>Prints the findings of one check as plain text.</summary>
internal static class ConsoleReport
{
    public static void Write(TextWriter output, string title, IReadOnlyList<Finding> findings)
    {
        output.WriteLine(title);
        output.WriteLine(new string('=', title.Length));
        output.WriteLine();

        if (findings.Count == 0)
        {
            output.WriteLine("No problems found.");
            return;
        }

        output.WriteLine($"Found: {findings.Count}");

        foreach (var finding in findings)
        {
            output.WriteLine();
            output.WriteLine(finding.Subject);
            output.WriteLine($"  Problem: {finding.Problem}");
            output.WriteLine($"  Why it matters: {finding.Why}");
            output.WriteLine("  SQL to review before running:");
            foreach (var line in finding.Sql.ReplaceLineEndings("\n").Split('\n'))
            {
                output.WriteLine($"    {line}");
            }
        }
    }
}
