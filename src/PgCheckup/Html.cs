using System.Net;

namespace PgCheckup;

/// <summary>
/// A piece of HTML. <see cref="Of"/> turns every value that is not already HTML into plain text,
/// so a table name or a query can never add its own tags to the page.
/// </summary>
internal sealed record Html(string Text)
{
    public static Html Of(FormattableString template) => new(string.Format(
        template.Format,
        [.. template.GetArguments().Select(value => value is Html html ? html.Text : WebUtility.HtmlEncode(value?.ToString()))]));

    public static Html Join(IEnumerable<Html> parts) => new(string.Concat(parts.Select(part => part.Text)));

    public static Html Each<T>(IEnumerable<T> items, Func<T, Html> render) => Join(items.Select(render));
}
