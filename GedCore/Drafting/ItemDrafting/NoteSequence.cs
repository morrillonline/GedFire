using GedCore.Apply;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>
/// One record's notes in order, as the note entries leave them one by one: the held notes first, then each entry's
/// effect. A note is named by the start of its text, which must name exactly one note.
/// </summary>
internal sealed class NoteSequence(string record, IEnumerable<string> held)
{
    sealed class Slot(string text, bool held)
    {
        public string Text { get; set; } = text;

        // Whether the file holds this note as it stands; a note an entry wrote or rewrote is not yet held.
        public bool Held { get; set; } = held;

        // The note this one was placed after by an entry, so later entries after the same note follow it.
        public Slot? Anchor { get; set; }
    }

    readonly List<Slot> _slots = [.. held.Select(text => new Slot(NodeBuilder.NormalizeText(text), held: true))];

    /// <summary>The held note <paramref name="start"/> names, or null with the problem.</summary>
    public int? FindHeld(string start, out string? problem) => Find(start, heldOnly: true, out problem);

    /// <summary>The note, held or written by an earlier entry, <paramref name="start"/> names, or null with the problem.</summary>
    public int? FindAny(string start, out string? problem) => Find(start, heldOnly: false, out problem);

    public string TextAt(int index) => _slots[index].Text;

    public bool IsHeld(int index) => _slots[index].Held;

    public void Remove(int index) => _slots.RemoveAt(index);

    public void Rewrite(int index, string text)
    {
        _slots[index].Text = text;
        _slots[index].Held = false;
    }

    /// <summary>Where <paramref name="text"/> stands: the note that already has it, else a new note at the end.</summary>
    public int Write(string text)
    {
        int existing = IndexOf(text);
        if (existing >= 0) return existing;
        _slots.Add(new Slot(text, held: false));
        return _slots.Count - 1;
    }

    /// <summary>The note with exactly this text, or -1.</summary>
    public int IndexOf(string text) => _slots.FindIndex(s => s.Text == text);

    /// <summary>
    /// Moves the note at <paramref name="index"/> to follow the note at <paramref name="anchor"/>, after any an earlier entry
    /// placed there, and returns the text of the note it then directly follows.
    /// </summary>
    public string PlaceAfter(int index, int anchor)
    {
        var moved = _slots[index];
        var anchorSlot = _slots[anchor];
        _slots.RemoveAt(index);
        int at = _slots.IndexOf(anchorSlot) + 1;
        while (at < _slots.Count && _slots[at].Anchor == anchorSlot) at++;
        moved.Anchor = anchorSlot;
        _slots.Insert(at, moved);
        return _slots[at - 1].Text;
    }

    /// <summary>The held notes that start with <paramref name="start"/>.</summary>
    public IReadOnlyList<string> HeldStarting(string start)
    {
        string wanted = Collapse(start);
        return [.. _slots.Where(s => s.Held && Collapse(s.Text).StartsWith(wanted, StringComparison.Ordinal)).Select(s => s.Text)];
    }

    /// <summary>The start of a note's text, enough to recognise it in a message.</summary>
    public static string Opening(string text)
    {
        string flat = Collapse(text);
        return flat.Length <= 60 ? flat : flat[..60].TrimEnd() + "…";
    }

    // A start may be copied from the printed page, where line breaks and runs of spaces show as one space.
    int? Find(string start, bool heldOnly, out string? problem)
    {
        problem = null;
        string wanted = Collapse(start);
        var starting = _slots.Select((slot, i) => (Slot: slot, Index: i))
            .Where(s => (!heldOnly || s.Slot.Held) && Collapse(s.Slot.Text).StartsWith(wanted, StringComparison.Ordinal))
            .ToList();
        var whole = starting.Where(s => Collapse(s.Slot.Text) == wanted).ToList();
        if (whole.Count == 1) return whole[0].Index;
        if (starting.Count == 1) return starting[0].Index;

        problem = starting.Count == 0
            ? $"{record} holds no note that starts \"{start}\""
            : $"\"{start}\" starts {starting.Count} notes on {record}: {string.Join("; ", starting.Select(s => $"\"{Opening(s.Slot.Text)}\""))}; quote more of the one you mean";
        return null;
    }

    internal static string Collapse(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
