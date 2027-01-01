using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace PgCheckup.Tests;

public class HtmlReportTests
{
    private const string ProjectUrl = "https://github.com/steve-nakjevski/pg-checkup";

    private static readonly Finding Problem = new("public.orders", "It is broken.", "It makes things slow.", "fix orders;");

    private static readonly Finding Keep = new("public.needed", "Nothing used it.", "You should keep this index.", null);

    [Theory]
    [InlineData(0, "No problems found")]
    [InlineData(1, "1 problem found")]
    [InlineData(3, "3 problems found")]
    public void Starts_with_the_number_of_problems(int count, string headline)
    {
        var page = Render(Check("Dead rows") with { Findings = [.. Enumerable.Repeat(Problem, count)] });

        Assert.Equal(headline, page.QuerySelector("h1")!.TextContent);
    }

    [Fact]
    public void Does_not_say_all_is_well_when_a_check_could_not_run()
    {
        var page = Render(Check("Slow queries") with { NotChecked = "The extension is off." }, Check("Dead rows"));

        Assert.Equal("No problems found, but 1 check could not run", page.QuerySelector("h1")!.TextContent);
        Assert.Contains("Not checked", SummaryOf(page, "Slow queries"));
        var section = Section(page, "Slow queries");
        Assert.Contains("The extension is off.", section.TextContent);
        Assert.DoesNotContain("No problems", section.TextContent);
    }

    [Fact]
    public void Says_at_the_top_that_a_check_could_not_run_when_there_are_problems_too()
    {
        var page = Render(
            Check("Slow queries") with { NotChecked = "The extension is off." },
            Check("Dead rows") with { Findings = [Problem] });

        Assert.Equal("1 problem found, but 1 check could not run", page.QuerySelector("h1")!.TextContent);
    }

    [Fact]
    public void Names_the_database_the_version_and_the_time()
    {
        var header = Render(Check("Dead rows")).QuerySelector("header")!.TextContent;

        Assert.Contains("shop", header);
        Assert.Contains("PostgreSQL 18.7", header);
        Assert.Contains("2027-01-01 at 20:15 UTC", header);
    }

    [Fact]
    public void Links_every_check_in_the_summary_to_its_section()
    {
        var page = Render(
            Check("Dead rows") with { Findings = [Problem, Problem] },
            Check("Slow queries"),
            new CheckResult("Largest tables", null));

        var links = page.QuerySelectorAll("nav a");

        Assert.Equal(3, links.Length);
        Assert.All(links, link => Assert.NotNull(page.QuerySelector($"section{link.GetAttribute("href")}")));
        Assert.Contains("2 problems", SummaryOf(page, "Dead rows"));
        Assert.Contains("No problems", SummaryOf(page, "Slow queries"));
        Assert.Contains("Information", SummaryOf(page, "Largest tables"));
    }

    [Fact]
    public void Puts_the_most_important_problems_first()
    {
        var page = Render(
            new CheckResult("Sizes", null),
            new CheckResult("Healthy", Importance.High),
            new CheckResult("Low", Importance.Low) { Findings = [Problem] },
            new CheckResult("Only to keep", Importance.Low) { Findings = [Keep] },
            new CheckResult("High", Importance.High) { Findings = [Problem] },
            new CheckResult("Not checked", Importance.High) { NotChecked = "It is off." },
            new CheckResult("Medium", Importance.Medium) { Findings = [Problem] });

        string[] expected = ["High", "Medium", "Low", "Not checked", "Only to keep", "Healthy", "Sizes"];
        Assert.Equal(expected, page.QuerySelectorAll("main h2").Select(title => title.TextContent));
        Assert.Equal(expected, page.QuerySelectorAll("nav .name").Select(name => name.TextContent));
    }

    [Fact]
    public void Shows_the_problem_the_reason_and_the_exact_sql()
    {
        const string sql = "-- Look at this first.\nselect '<b>' && \"a\"\n  from t;\n\n-- Then this.\nselect 1;";
        var page = Render(Check("Dead rows") with { Findings = [Problem with { Sql = sql }] });

        var finding = page.QuerySelector("article")!;
        Assert.Equal("public.orders", finding.QuerySelector("h3")!.TextContent);
        Assert.Contains("It is broken.", finding.TextContent);
        Assert.Contains("It makes things slow.", finding.TextContent);
        Assert.Contains("SQL to review before running", finding.TextContent);
        // The copy button copies the text of this element.
        Assert.Equal(sql, finding.QuerySelector("pre code")!.TextContent);
        Assert.Single(finding.QuerySelectorAll("button"));
    }

    [Fact]
    public void Shows_no_sql_for_an_index_that_must_stay_and_does_not_count_it()
    {
        var page = Render(Check("Unused indexes") with { Findings = [Keep, Problem] });

        Assert.Equal("1 problem found", page.QuerySelector("h1")!.TextContent);
        Assert.Contains("1 problem, 1 to keep", SummaryOf(page, "Unused indexes"));
        // The problem comes first, because it needs work.
        var findings = page.QuerySelectorAll("article");
        Assert.Equal(["public.orders", "public.needed"], findings.Select(finding => finding.QuerySelector("h3")!.TextContent));
        Assert.Contains("Nothing to change", findings[1].TextContent);
        Assert.Empty(findings[1].QuerySelectorAll("pre, button"));
    }

    [Fact]
    public void Shows_the_notes_above_the_findings()
    {
        var page = Render(Check("Unused indexes") with { Findings = [Problem], Notes = ["Look at the replica."] });

        var text = Section(page, "Unused indexes").TextContent;
        Assert.InRange(text.IndexOf("Look at the replica.", StringComparison.Ordinal), 0, text.IndexOf("fix orders;", StringComparison.Ordinal));
    }

    [Fact]
    public void Shows_facts_as_information()
    {
        var page = Render(new CheckResult("Largest tables", null)
        {
            Facts = [new Fact("public.big", "table", "50 MB", 50_000_000), new Fact("public.big_idx", "index on public.big", "5 MB", 5_000_000)],
        });

        Assert.Equal("No problems found", page.QuerySelector("h1")!.TextContent);
        var section = Section(page, "Largest tables").TextContent;
        Assert.Contains("public.big_idx", section);
        Assert.Contains("index on public.big", section);
        Assert.Contains("5 MB", section);
        Assert.DoesNotContain("No problems", section);
    }

    [Fact]
    public void Shows_text_from_the_database_as_text()
    {
        const string evil = "</code></pre><script>alert(1)</script><img src=x onerror=\"alert(2)\">'&amp;";
        var page = Parse(HtmlReport.Render(new Report(evil, evil, DateTime.UnixEpoch,
        [
            new CheckResult("Findings", Importance.High) { Findings = [new Finding(evil, evil, evil, evil)], Notes = [evil] },
            new CheckResult("Not checked", Importance.High) { NotChecked = evil },
            new CheckResult("Facts", null) { Facts = [new Fact(evil, evil, evil, 1)] },
        ])));

        Assert.Empty(page.QuerySelectorAll("img"));
        Assert.DoesNotContain(page.QuerySelectorAll("script"), script => script.TextContent.Contains("alert"));
        Assert.Equal(evil, page.QuerySelector("h3")!.TextContent);
        Assert.Equal(evil, page.QuerySelector("pre code")!.TextContent);
        Assert.Contains(evil, page.Title);
        Assert.Contains(evil, page.QuerySelector("header")!.TextContent);
        Assert.Contains(evil, Section(page, "Not checked").TextContent);
        Assert.Contains(evil, Section(page, "Facts").TextContent);
    }

    [Fact]
    public void Needs_nothing_from_the_internet()
    {
        var html = HtmlReport.Render(Report(Check("Dead rows") with { Findings = [Problem] }));

        Assert.Empty(Parse(html).QuerySelectorAll("link, [src]"));
        Assert.DoesNotContain("url(", html);
        Assert.DoesNotContain("@import", html);
        // The link to the project loads nothing until someone clicks it.
        Assert.DoesNotContain("http", html.Replace($"<a href=\"{ProjectUrl}\">", ""));
    }

    [Fact]
    public void Links_to_the_project_in_the_footer()
    {
        var link = Render(Check("Dead rows")).QuerySelector($"footer a[href='{ProjectUrl}']");

        Assert.NotNull(link);
        Assert.Contains("GitHub", link.TextContent);
    }

    [Fact]
    public void Warns_that_the_report_can_hold_private_data()
    {
        Assert.Contains("private data", Render(Check("Dead rows")).Body!.TextContent);
    }

    private static CheckResult Check(string title) => new(title, Importance.High);

    private static Report Report(params CheckResult[] results) =>
        new("shop", "18.7", new DateTime(2027, 1, 1, 20, 15, 0, DateTimeKind.Utc), results);

    private static IDocument Render(params CheckResult[] results) => Parse(HtmlReport.Render(Report(results)));

    private static IDocument Parse(string html) => new HtmlParser().ParseDocument(html);

    private static string SummaryOf(IDocument page, string title) =>
        page.QuerySelectorAll("nav a").Single(link => link.QuerySelector(".name")!.TextContent == title).TextContent;

    private static IElement Section(IDocument page, string title) =>
        page.QuerySelectorAll("main section").Single(section => section.QuerySelector("h2")!.TextContent == title);
}
