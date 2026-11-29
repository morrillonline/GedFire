namespace GedFire.Gen;

/// <summary>Fills the page template and writes finished pages to disk.</summary>
internal sealed class SitePageWriter(string templateText)
{
    public void Write(string path, WebPage page, string title) =>
        WriteFile(path, Render(page, title));

    string Render(WebPage page, string title)
    {
        string html = templateText;
        html = html.Replace("<insert title>", Html.Escape(title));
        html = html.Replace("<insert stylesheet>", "");
        html = html.Replace("<insert body>", page.FinalizeBody());
        return html;
    }

    static void WriteFile(string path, string content)
    {
        using var sw = new StreamWriter(path, append: false,
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        sw.Write(content);
    }
}
