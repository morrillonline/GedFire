namespace GedCore;

/// <summary>An absolute http or https address.</summary>
public static class WebAddress
{
    public static bool Is(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
