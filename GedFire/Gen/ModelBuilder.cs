using GedCore;
using GedFire.Gen.ModelBuilding;

namespace GedFire.Gen;

/// <summary>Builds a <see cref="GedModel"/> from a parsed <see cref="GedDocument"/>.</summary>
public static class ModelBuilder
{
    public static GedModel Build(GedDocument doc)
    {
        // Each build gets its own parsers and pending references, so builds can never interfere.
        var pending = new PendingReferences();
        var sourceRefs = new SourceRefParser(pending);
        var mediaLinks = new MediaLinkParser(pending);
        var notes = new NoteParser(pending, sourceRefs);
        var events = new EventParser(sourceRefs, mediaLinks);
        var individuals = new IndividualParser(pending, events, sourceRefs, notes, mediaLinks);
        var families = new FamilyParser(pending, events, sourceRefs, notes, mediaLinks);

        var model = new GedModel { Records = doc.ByXref };

        // Pass 1: create objects from level-0 records.
        foreach (var rec in doc.Records)
        {
            switch (rec.Tag)
            {
                case "INDI":
                    var indi = individuals.Parse(rec);
                    model.Individuals[indi.Xref] = indi;
                    break;
                case "FAM":
                    var fam = families.Parse(rec);
                    model.Families[fam.Xref] = fam;
                    model.GedcomFamilies.Add(fam);  // preserve GEDCOM insertion order
                    break;
                case "SOUR":
                    var src = RecordParsers.ParseSource(rec);
                    model.Sources[src.Xref] = src;
                    break;
                case "OBJE" when rec.Xref is not null:
                    var media = RecordParsers.ParseMedia(rec);
                    model.Media[media.Xref] = media;
                    break;
                case "NOTE" or "SNOTE" when rec.Xref is not null:
                    notes.RegisterShared(rec);
                    break;
            }
        }

        // Pass 2: resolve xrefs.
        new PointerResolver(pending).Resolve(model);

        model.CitingStructures = CitationIndex.Build(doc);

        // Pass 3: sort individuals for the index.
        SortForIndex(model);

        return model;
    }

    // VB uses String.Compare(x,y,False) = case-sensitive InvariantCulture, where "_" sorts before letters
    // (symbols precede A-Z in Unicode collation), matching the original index. Also called by PrivacyFilter
    // after placeholder names change sort keys.
    internal static void SortForIndex(GedModel model)
    {
        model.SortedIndividuals = [.. model.Individuals.Values
            .OrderBy(i => i.LastName,      StringComparer.InvariantCulture)
            .ThenBy(i => i.FirstMiddle(),  StringComparer.InvariantCulture)
            .ThenBy(i => GedDate.ParseYear(i.Birth?.Date))];
    }
}
