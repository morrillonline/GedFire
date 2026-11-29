using System.Text;
using GedCore.Apply;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Renders a person's or family's media as figures, resolving each file against --media-dir. A resolved image
/// carries a data-crop attribute so a theme can adopt cropping. Collects the warnings and the files to stage.
/// </summary>
internal sealed class MediaRenderer(MediaOptions media)
{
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

    // A person's first OBJE link is their portrait. It is consumed by position whether or not it renders:
    // a missing file still occupies the portrait slot rather than falling through to the gallery.
    public void WritePortrait(GedIndividual person, WebPage page)
    {
        var link = person.Media.FirstOrDefault();
        if (link == null) return;
        string html = RenderLink(link, asPortrait: true);
        if (html.Length > 0) page.Write(html);
    }

    // The couple's remaining photos plus family-level media, once per family page. Deduplicated by target
    // media object, since a couple photo is typically linked from both spouses, and the portraits' objects
    // are excluded because the parent cards already show them.
    public void WriteGallery(GedFamily fam, WebPage page)
    {
        var seen = new HashSet<GedMediaObject>();
        if (fam.Husband?.Media.FirstOrDefault() is { } hPortrait) seen.Add(hPortrait.Target);
        if (fam.Wife?.Media.FirstOrDefault() is { } wPortrait) seen.Add(wPortrait.Target);

        var links = new List<GedMediaLink>();
        void Collect(IEnumerable<GedMediaLink> candidates)
        {
            foreach (var link in candidates)
                if (seen.Add(link.Target))
                    links.Add(link);
        }
        if (fam.Husband != null) Collect(fam.Husband.Media.Skip(1));
        if (fam.Wife    != null) Collect(fam.Wife.Media.Skip(1));
        Collect(fam.Media);
        if (links.Count == 0) return;

        var sb = new StringBuilder();
        foreach (var link in links)
            sb.Append(RenderLink(link, asPortrait: false));
        if (sb.Length == 0) return;

        page.Write("<section class=\"gallery\">\r\n");
        page.Write(sb.ToString());
        page.Write("</section>\r\n");
    }

    // A figure with an img for an "image/" file, or a plain link titled by the display title for anything
    // else (a scanned will as a PDF); "" when the file can't be resolved.
    string RenderLink(GedMediaLink link, bool asPortrait)
    {
        var file = link.Target.Files.FirstOrDefault(
                       f => f.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                   ?? link.Target.Files.FirstOrDefault();
        if (file == null) return "";

        string? src = ResolveSrc(file.Path, link.Target.Xref);
        if (src == null) return "";

        bool isImage = file.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        string? displayTitle = link.DisplayTitle;
        string title = displayTitle ?? "Photograph";

        var sb = new StringBuilder();
        sb.Append("<figure class=\"").Append(asPortrait ? "portrait" : "media").Append("\">");
        if (isImage)
        {
            sb.Append("<img src=\"").Append(EscapeAttribute(src)).Append("\" alt=\"").Append(EscapeAttribute(title)).Append('"');
            if (link.Crop != null)
                sb.Append(" data-crop=\"").Append(CropAttribute(link.Crop)).Append('"');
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
