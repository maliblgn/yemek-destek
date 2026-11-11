using Microsoft.AspNetCore.Mvc.Rendering;

namespace YemekDestek.Web.Infrastructure;

public static class HtmlHelpers
{
    /// <summary>"active" when the current request is served by one of the given controllers.</summary>
    public static string ActiveIf(this IHtmlHelper html, params string[] controllers)
    {
        var current = html.ViewContext.RouteData.Values["controller"]?.ToString();
        return controllers.Any(c => string.Equals(c, current, StringComparison.OrdinalIgnoreCase)) ? "active" : string.Empty;
    }

    public static string? AriaCurrent(this IHtmlHelper html, params string[] controllers) =>
        html.ActiveIf(controllers) == "active" ? "page" : null;
}
