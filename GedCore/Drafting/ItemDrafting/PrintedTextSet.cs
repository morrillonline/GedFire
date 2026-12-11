namespace GedCore.Drafting.ItemDrafting;

/// <summary>The citation texts one person's page prints as biography, as the note withdrawals leave them.</summary>
internal sealed class PrintedTextSet(IEnumerable<PrintedCitationText> held)
{
    readonly List<PrintedCitationText> _texts = [.. held];

    public IReadOnlyList<PrintedCitationText> Remaining => _texts;

    /// <summary>The texts that start with <paramref name="start"/>, compared as the page shows them.</summary>
    public List<PrintedCitationText> Starting(string start)
    {
        string wanted = NoteSequence.Collapse(start);
        return [.. _texts.Where(t => NoteSequence.Collapse(t.Text).StartsWith(wanted, StringComparison.Ordinal))];
    }

    public void Remove(PrintedCitationText text) => _texts.Remove(text);
}
