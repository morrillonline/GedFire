using GedCore;

namespace GedFire.Gen.ModelBuilding;

/// <summary>Reads a record's "OBJE @M…@" children into links queued for pass-2 resolution.</summary>
internal sealed class MediaLinkParser(PendingReferences pending)
{
    public void AddIndividualLink(GedRecord child, GedIndividual owner) => Add(child, pending.IndividualMedia, owner);

    public void AddFamilyLink(GedRecord child, GedFamily owner) => Add(child, pending.FamilyMedia, owner);

    public void AddEventLink(GedRecord child, GedEvent owner) => Add(child, pending.EventMedia, owner);

    // Only pointer payloads are handled (a 5.5-style inline OBJE is skipped; the master is 7.0).
    static void Add<TOwner>(
        GedRecord child, Dictionary<TOwner, List<PendingReferences.MediaLink>> links, TOwner owner) where TOwner : notnull
    {
        if (!child.IsPointerValue) return;
        if (!links.TryGetValue(owner, out var list))
            links[owner] = list = [];
        list.Add(new PendingReferences.MediaLink(
            child.Value, child.FirstChild("TITL")?.FullValue(), ParseCrop(child.FirstChild("CROP"))));
    }

    static GedCrop? ParseCrop(GedRecord? cropRec)
    {
        if (cropRec == null) return null;
        return new GedCrop(
            ParseIntOrNull(cropRec.FirstChild("TOP")?.Value),
            ParseIntOrNull(cropRec.FirstChild("LEFT")?.Value),
            ParseIntOrNull(cropRec.FirstChild("HEIGHT")?.Value),
            ParseIntOrNull(cropRec.FirstChild("WIDTH")?.Value));
    }

    static int? ParseIntOrNull(string? s) => int.TryParse(s, out int v) ? v : null;
}
