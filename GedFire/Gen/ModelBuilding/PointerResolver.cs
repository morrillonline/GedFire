using GedCore;
using GedCore.Apply;

namespace GedFire.Gen.ModelBuilding;

/// <summary>Pass 2: resolves the xrefs collected while parsing into object-graph references.</summary>
internal sealed class PointerResolver(PendingReferences pending)
{
    public void Resolve(GedModel model)
    {
        ResolveSharedNotes();
        ResolveIndividualFamilies(model);
        ResolveFamilyMembers(model);

        ResolveMediaLinks(model, pending.IndividualMedia, i => i.Media);
        ResolveMediaLinks(model, pending.FamilyMedia, f => f.Media);
        ResolveMediaLinks(model, pending.EventMedia, e => e.Media);

        ResolveSources(model);
        ResolveCitationLinks(model);
    }

    void ResolveCitationLinks(GedModel model)
    {
        foreach (var (sref, xrefs) in pending.CitationMedia)
        {
            var linked = xrefs
                .SelectMany(xref => model.Media.TryGetValue(xref, out var media) ? media.Files : [])
                .FirstOrDefault(file => WebAddress.Is(file.Path));
            sref.Url = linked?.Path ?? "";
            sref.UrlTitle = linked?.Title ?? "";
        }
    }

    // A dangling pointer keeps its literal value (legacy behavior).
    void ResolveSharedNotes()
    {
        foreach (var (note, xref) in pending.NotePointers)
            if (pending.SharedNotes.TryGetValue(xref, out var shared))
            {
                note.Text = shared.Text;
                note.Mime = shared.Mime;
            }
            else
                note.Text = xref;
    }

    void ResolveIndividualFamilies(GedModel model)
    {
        foreach (var indi in model.Individuals.Values)
        {
            if (pending.ParentFamilyXrefs.TryGetValue(indi, out var parentXref) &&
                model.Families.TryGetValue(parentXref, out var parentFamily))
                indi.FamChild = parentFamily;

            if (pending.SpouseFamilyXrefs.TryGetValue(indi, out var spouseXrefs))
                foreach (var xref in spouseXrefs)
                    if (model.Families.TryGetValue(xref, out var spouseFamily))
                        indi.FamSpouse.Add(spouseFamily);
        }
    }

    void ResolveFamilyMembers(GedModel model)
    {
        foreach (var fam in model.Families.Values)
        {
            if (pending.HusbandXrefs.TryGetValue(fam, out var husbXref) &&
                model.Individuals.TryGetValue(husbXref, out var husband))
                fam.Husband = husband;

            if (pending.WifeXrefs.TryGetValue(fam, out var wifeXref) &&
                model.Individuals.TryGetValue(wifeXref, out var wife))
                fam.Wife = wife;

            if (pending.ChildXrefs.TryGetValue(fam, out var childXrefs))
                foreach (var xref in childXrefs)
                    if (model.Individuals.TryGetValue(xref, out var child))
                        fam.Children.Add(child);
        }
    }

    // Preserves document order; a dangling or @VOID@ target simply yields no link.
    static void ResolveMediaLinks<TOwner>(
        GedModel model,
        Dictionary<TOwner, List<PendingReferences.MediaLink>> links,
        Func<TOwner, List<GedMediaLink>> mediaOf) where TOwner : notnull
    {
        foreach (var (owner, ownerLinks) in links)
        {
            var target = mediaOf(owner);
            foreach (var link in ownerLinks)
                if (model.Media.TryGetValue(link.Xref, out var media))
                    target.Add(new GedMediaLink(media, link.Title, link.Crop));
        }
    }

    void ResolveSources(GedModel model)
    {
        foreach (var (sref, xref) in pending.SourceXrefs)
        {
            if (!model.Sources.TryGetValue(xref, out var source)) continue;
            sref.GlobalSource = source;
            sref.Author      = source.Author;
            sref.Title       = source.Title;
            sref.Publication = source.Publication;
            sref.Abbreviation = source.Abbreviation;

            ReadDirectives(sref, source);
        }
    }

    // The FTM export puts the pre-formatted citation on the first line with directive lines after it, so the
    // note must not be stripped greedily: its text is the citation base the page renders.
    static void ReadDirectives(GedSourceRef sref, GedSourceRecord source)
    {
        if (source.NoteRaw.Length == 0) return;

        string note = FtmCitationText.ParseSourceNote(source.NoteRaw, out bool noCitation, out string shortCitation);
        sref.Note          = note;
        sref.ShortCitation = shortCitation.Length > 0 ? shortCitation : sref.ShortCitation;
        // A NoCitation source is the "Personal note" pseudo-source (@S00257@): it carries research prose, not a
        // bibliographic reference, so it is a NOTE rendered as body text near the person, never a footnote.
        if (noCitation) { sref.NoCitation = true; sref.IsNote = true; }
    }
}
