using GedCore;

namespace GedFire.Gen;

/// <summary>
/// Generates the card-based HTML for a genealogy site: one page per family and a paged Index of Names.
/// Each page's pieces are written by their own classes; this class wires them together and runs the pass.
/// </summary>
public sealed class SiteGenerator
{
    readonly GedModel _model;
    readonly FamilyUrlResolver _urls = new();
    readonly SitePageWriter _pages;
    readonly MediaRenderer _media;
    readonly FamilyPageWriter _familyPage;
    // URLs of the family pages actually written. The resolver mints URLs for families the generator skips
    // (no children, or no husband), and index links must not point at those.
    readonly HashSet<string> _writtenUrls = new(StringComparer.OrdinalIgnoreCase);

    public SiteGenerator(GedModel model, string templateText, MediaOptions? media = null)
    {
        _model = model;
        _pages = new SitePageWriter(templateText);
        _media = new MediaRenderer(media ?? MediaOptions.None);

        var sources = new SourceWriter();
        var notes = new NoteWriter(sources);
        var facts = new FactWriter(sources);
        var links = new PersonLinks(_urls);
        var marriages = new MarriageWriter(facts, sources, notes, links, _urls);
        _familyPage = new FamilyPageWriter(
            new ParentCardWriter(facts, sources, marriages, _media, links),
            new ParentBiographyWriter(notes),
            new ChildCardWriter(facts, notes, marriages, sources, _urls),
            sources,
            _media,
            new RegisterWriter(facts, sources, notes, _urls));
    }

    /// <summary>
    /// Non-fatal notices collected while generating — currently just missing or out-of-bounds media files.
    /// Populated by <see cref="Generate"/>; read after it returns.
    /// </summary>
    public IReadOnlyList<string> Warnings => _media.Warnings;

    public void Generate(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        GenerateFamilyPages(outputDir);
        new IndexPageWriter(_model, _urls, _writtenUrls, _pages).Write(outputDir);
        _media.Stage(outputDir);
    }

    public string GetIndividualUrl(GedIndividual indi) => _urls.IndividualUrl(indi);

    public string GetFamilyUrl(GedFamily fam) => _urls.FamilyUrl(fam);

    void GenerateFamilyPages(string dir)
    {
        foreach (var fam in _model.GedcomFamilies)
        {
            if (fam.Children.Count == 0) continue;
            // A family recorded with only a mother is anchored on her.
            if ((fam.Husband ?? fam.Wife) is not { } anchor) continue;

            string url = GetFamilyUrl(fam);
            var page = new WebPage { Url = url };
            _familyPage.Write(anchor, page, fam);
            _pages.Write(Path.Combine(dir, url), page, fam.Description());
            _writtenUrls.Add(url);
        }
    }
}
