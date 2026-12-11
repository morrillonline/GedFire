namespace GedCore.Drafting;

/// <summary>
/// One draft_changeset media entry: a media object to create or update, the people and families to link it to, and
/// whether its image is its person's portrait. An existing object named by <see cref="Xref"/> keeps its held files
/// when <see cref="Files"/> is null.
/// </summary>
public sealed record DraftMedia(string? Xref, string? Title, IReadOnlyList<DraftMediaFile>? Files, IReadOnlyList<DraftMediaLink> AttachTo)
{
    /// <summary>True marks the object's images as a portrait, false clears the mark, null leaves the medium as given or held.</summary>
    public bool? Portrait { get; init; }
}

/// <summary>One file of a drafted media object, as createOrUpdateMedia writes it.</summary>
public sealed record DraftMediaFile(string Path, string MediaType, string? Medium, string? Title);

/// <summary>One person or family a drafted media object is linked to, with the link's own title.</summary>
public sealed record DraftMediaLink(string? Person, string? Family, string? Title);
