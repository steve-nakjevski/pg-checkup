using System.Globalization;

namespace PgCheckup;

/// <summary>Writes the report as one HTML page that needs no other files.</summary>
public static class HtmlReport
{
    private static readonly Html Nothing = new("");

    public static string Render(Report report) => Html.Of(
        $"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{report.Database}: pg-checkup report</title>
        <style>
        {new Html(EmbeddedFile.Read("report.css"))}
        </style>
        </head>
        <body>
        <header id="top">
        <div class="page">
        <div class="result">
        <p class="product">pg-checkup</p>
        <h1>{report.Headline}</h1>
        {Counts(report)}
        <dl>
        <div><dt>Database</dt><dd>{report.Database}</dd></div>
        <div><dt>Server</dt><dd>PostgreSQL {report.PostgresVersion}</dd></div>
        <div><dt>Checked</dt><dd>{report.CreatedAt.ToString("yyyy-MM-dd 'at' HH:mm 'UTC'", CultureInfo.InvariantCulture)}</dd></div>
        </dl>
        </div>
        <nav aria-label="Summary">
        {Html.Each(report.Results, SummaryRow)}
        </nav>
        </div>
        </header>
        <main class="page">
        {Html.Each(report.Results, Section)}
        </main>
        <footer>
        <div class="page">
        <h2>Before you act on this report</h2>
        <ul>
        <li>pg-checkup only reads. It changed nothing in this database.</li>
        <li>Review each SQL statement before you run it, and try it on a test database first.</li>
        <li>This report can contain private data, such as the text of your queries. Read it before you share it.</li>
        </ul>
        <p><a href="#top">Back to the summary</a></p>
        <p class="project"><a href="https://github.com/steve-nakjevski/pg-checkup">pg-checkup on GitHub</a></p>
        </div>
        </footer>
        <script>
        {new Html(EmbeddedFile.Read("report.js"))}
        </script>
        </body>
        </html>

        """).Text;

    private static Html Counts(Report report)
    {
        var counts = report.Results
            .Where(result => result.ProblemCount > 0)
            .GroupBy(result => result.Importance!.Value)
            .Select(group => (Importance: group.Key, Count: group.Sum(result => result.ProblemCount)))
            .ToList();

        return counts.Count == 0
            ? Nothing
            : Html.Of($"""
                <ul class="counts">
                {Html.Each(counts, count => Html.Of($"<li>{Meter(count.Importance)}{count.Count} {Name(count.Importance)}</li>"))}
                </ul>
                """);
    }

    private static Html SummaryRow(CheckResult result) => Html.Of(
        $"""
        <a href="#{Id(result)}">{Mark(result)}<span class="name">{result.Title}</span> <span class="status">{result.Status}</span></a>

        """);

    private static Html Section(CheckResult result) => Html.Of(
        $"""
        <section id="{Id(result)}">
        <div class="heading">
        {Mark(result)}<h2>{result.Title}</h2>
        <p>{Level(result)}</p>
        </div>
        {(result.NotChecked is null ? Nothing : Html.Of($"<p class=\"not-checked\">{result.NotChecked}</p>"))}
        {Notes(result.Notes)}
        {Html.Each(result.Findings.OrderByDescending(finding => finding.IsProblem), Article)}
        {Facts(result.Facts)}
        </section>

        """);

    private static string Level(CheckResult result) => result.ProblemCount > 0
        ? $"{result.Status}, {Name(result.Importance!.Value)} importance"
        : result.Status;

    private static Html Notes(IReadOnlyList<string> notes) => notes.Count == 0
        ? Nothing
        : Html.Of($"<ul class=\"notes\">{Html.Each(notes, note => Html.Of($"<li>{note}</li>"))}</ul>");

    private static Html Article(Finding finding) => Html.Of(
        $"""
        <article>
        <div>
        <h3>{Breakable(finding.Subject)}</h3>
        <p>{finding.Problem}</p>
        <p class="why">{finding.Why}</p>
        </div>
        {(finding.Sql is null ? Html.Of($"<p class=\"keep\">Nothing to change. Keep this index.</p>") : Sql(finding.Sql))}
        </article>

        """);

    // The button stays hidden when scripts are off, because it would do nothing.
    private static Html Sql(string sql) => Html.Of(
        $"""
        <div class="sql">
        <div class="bar"><span>SQL to review before running</span><button type="button" aria-live="polite" hidden>Copy</button></div>
        <pre tabindex="0"><code>{WithComments(sql)}</code></pre>
        </div>
        """);

    /// <summary>Marks the comment lines, so the warnings in them stand out.</summary>
    private static Html WithComments(string sql) => new(string.Join('\n', sql.ReplaceLineEndings("\n").Split('\n').Select(line =>
        (line.StartsWith("--", StringComparison.Ordinal) ? Html.Of($"<span>{line}</span>") : Html.Of($"{line}")).Text)));

    private static Html Facts(IReadOnlyList<Fact> facts)
    {
        if (facts.Count == 0)
        {
            return Nothing;
        }

        var largest = Math.Max(1, facts.Max(fact => fact.Bytes));
        return Html.Of($"<ol class=\"facts\">{Html.Each(facts, fact => Html.Of(
            $"""
            <li>
            <span class="subject">{Breakable(fact.Subject)}</span> <span class="detail">{Breakable(fact.Detail)}</span> <span class="size">{fact.Size}</span>
            <span class="share"><span style="width:{Math.Max(1, (int)(100.0 * fact.Bytes / largest))}%"></span></span>
            </li>

            """))}</ol>");
    }

    /// <summary>Lets a long name continue on the next line after an underscore.</summary>
    private static Html Breakable(string name) => new(Html.Of($"{name}").Text.Replace("_", "_<wbr>"));

    private static Html Mark(CheckResult result) => result switch
    {
        { NotChecked: not null } => new("<span class=\"mark unknown\" aria-hidden=\"true\">?</span>"),
        { Importance: null } => new("<span class=\"mark info\" aria-hidden=\"true\">i</span>"),
        { ProblemCount: 0 } => new("<span class=\"mark good\" aria-hidden=\"true\">\u2713</span>"),
        _ => Meter(result.Importance.Value),
    };

    /// <summary>Three bars. The more of them are filled, the more important it is.</summary>
    private static Html Meter(Importance importance) => Html.Of(
        $"<span class=\"meter {Name(importance)}\" aria-hidden=\"true\"><i></i><i></i><i></i></span>");

    private static string Name(Importance importance) => importance.ToString().ToLowerInvariant();

    private static string Id(CheckResult result) => result.Title.ToLowerInvariant().Replace(' ', '-');
}
