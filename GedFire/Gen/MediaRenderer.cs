using System.Text;
using GedCore.Apply;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Renders a person's or family's media as figures, resolving each file against --media-dir: a person's portrait for
/// their card, and the figures of the biography section, full width for a landscape image and narrower and centered
/// for one at least as tall as it is wide. A resolved image carries a data-crop attribute so a theme can adopt
/// cropping. Collects the warnings and the files to stage.
/// </summary>
internal sealed class MediaRenderer(MediaOptions media)
{
    const string BiographyFigure = "bio-media";

    // Written into the page, so the figures fit the biography section with any template.
    public const string BiographyStyle =
        "<style>section.bio figure.bio-media{margin:1em 0}section.bio figure.bio-media img{display:block;width:100%;height:auto}" +
        "section.bio figure.bio-media.tall{width:60%;min-width:min(100%,20em);margin-left:auto;margin-right:auto}" +
        "section.bio figure.bio-media figcaption{font-size:.9em;margin-top:.4em}</style>\r\n";

    // Only the browser knows the shape of an image as shown (a URL, a rotated photograph), so it marks the tall ones.
    const string MarkTall = " onload=\"if(this.naturalHeight>=this.naturalWidth)this.parentNode.classList.add('tall')\"";

    readonly List<string> _warnings = [];
    // Relative (unescaped) paths confirmed to exist under the media dir and referenced by rendered HTML.
    // Absolute-URL payloads never appear here.
    readonly HashSet<string> _stagedRelativePaths = new(StringComparer.Ordinal);

    /// <summary>Missing or out-of-bounds media: a dangling FILE payload skips its figure rather than failing the run.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    public void Stage(string outputDir)
    {
        if (media.MediaDir != null)
            MediaStager.Stage(media.MediaDir, outputDir, _stagedRelativePaths);
    }

    /// <summary>The image marked as the person's portrait, small on their card.</summary>
    public void WritePortrait(GedIndividual person, WebPage page)
    {
        if (person.Portrait is not { } link) return;
        string html = RenderLink(link, link.Target.PortraitFile!, "portrait");
        if (html.Length > 0) page.Write(html);
    }

    /// <summary>Each link as a figure of the biography section, its caption beneath; "" when none resolves.</summary>
    public string BiographyFigures(IEnumerable<GedMediaLink> links)
    {
        var sb = new StringBuilder();
        foreach (var link in links)
            if (DisplayedFile(link.Target) is { } file)
                sb.Append(RenderLink(link, file, BiographyFigure));
        return sb.ToString();
    }

    // An object's first image, else its first file (a scanned will as a PDF).
    static GedMediaFile? DisplayedFile(GedMediaObject target) =>
        target.Files.FirstOrDefault(f => f.IsImage) ?? target.Files.FirstOrDefault();

    // A figure with an img for an "image/" file, or a plain link titled by the display title for anything
    // else; "" when the file can't be resolved.
    string RenderLink(GedMediaLink link, GedMediaFile file, string figureClass)
    {
        string? src = ResolveSrc(file.Path, link.Target.Xref);
        if (src == null) return "";

        string? displayTitle = link.DisplayTitle;
        string title = displayTitle ?? "Photograph";

        var sb = new StringBuilder();
        sb.Append("<figure class=\"").Append(figureClass).Append("\">");
        if (file.IsImage)
        {
            sb.Append("<img src=\"").Append(EscapeAttribute(src)).Append("\" alt=\"").Append(EscapeAttribute(title)).Append('"');
            if (link.Crop != null)
                sb.Append(" data-crop=\"").Append(CropAttribute(link.Crop)).Append('"');
            if (figureClass == BiographyFigure) sb.Append(MarkTall);
            sb.Append('>');
        }
        else
        {
            sb.Append("<a href=\"").Append(EscapeAttribute(src)).Append("\">").Append(Escape(title)).Append("</a>");
        }
        if (displayTitle != null)
            sb.Append("<figcaption>").Append(Escape(title)).Append("</figcaption>");
        sb.Append("</figure>\r\n");
        return sb.ToString();
    }

    // Resolves a FILE payload to the URL used in HTML, checking the file exists under the media dir (a relative
    // path with no media dir is unresolvable). Absolute URLs pass through unstaged and unchecked. A path that
    // resolves outside the media dir (traversal) is rejected like a missing one.
    string? ResolveSrc(string filePath, string objeXref)
    {
        if (MediaPaths.IsAbsoluteUrl(filePath)) return filePath;

        if (media.MediaDir == null)
        {
            _warnings.Add($"no --media-dir given; skipping media for {objeXref}: {filePath}");
            return null;
        }

        string relative = MediaPaths.UnescapeFilePath(filePath);
        string mediaRoot = Path.GetFullPath(media.MediaDir);
        string full = Path.GetFullPath(Path.Combine(mediaRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (full != mediaRoot && !full.StartsWith(mediaRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            _warnings.Add($"media path escapes --media-dir, skipped for {objeXref}: {filePath}");
            return null;
        }
        if (!File.Exists(full))
        {
            _warnings.Add($"media file missing for {objeXref}: {relative}");
            return null;
        }

        _stagedRelativePaths.Add(relative);
        return media.MediaBaseUrl + filePath;
    }

    static string CropAttribute(GedCrop crop) =>
        string.Join(",", new[] { crop.Top, crop.Left, crop.Height, crop.Width }
            .Select(v => v?.ToString() ?? ""));
}
