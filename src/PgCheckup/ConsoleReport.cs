namespace PgCheckup;

/// <summary>Prints the results of the checks as plain text.</summary>
internal static class ConsoleReport
{
    public static void Write(TextWriter output, IReadOnlyList<CheckResult> results)
    {
        foreach (var result in results)
        {
            output.WriteLine(result.Title);
            output.WriteLine(new string('=', result.Title.Length));
            output.WriteLine();
            WriteResult(output, result);
            output.WriteLine();
        }
    }

    private static void WriteResult(TextWriter output, CheckResult result)
    {
        if (result.NotChecked is not null)
        {
            output.WriteLine($"Not checked. {result.NotChecked}");
            return;
        }

        foreach (var note in result.Notes)
        {
            output.WriteLine($"Note: {note}");
        }

        if (result.Notes.Count > 0)
        {
            output.WriteLine();
        }

        if (result.Facts.Count > 0)
        {
            foreach (var fact in result.Facts)
            {
                output.WriteLine($"{fact.Subject}: {fact.Detail}");
            }

            return;
        }

        WriteFindings(output, result.Findings);
    }

    private static void WriteFindings(TextWriter output, IReadOnlyList<Finding> findings)
    {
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
            if (finding.Sql is null)
            {
                continue;
            }

            output.WriteLine("  SQL to review before running:");
            foreach (var line in finding.Sql.ReplaceLineEndings("\n").Split('\n'))
            {
                output.WriteLine($"    {line}");
            }
        }
    }
}
