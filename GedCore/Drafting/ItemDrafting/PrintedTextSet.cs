namespace GedCore.Drafting.ItemDrafting;

/// <summary>The paragraphs one person's name prints in the biography, as the note withdrawals leave them.</summary>
internal sealed class PrintedTextSet(IEnumerable<PrintedNameText> held)
{
    readonly List<PrintedNameText> _texts = [.. held];

    public IReadOnlyList<PrintedNameText> Remaining => _texts;

    /// <summary>The texts that start with <paramref name="start"/>, compared as the page shows them.</summary>
    public List<PrintedNameText> Starting(string start)
    {
        string wanted = NoteSequence.Collapse(start);
        return [.. _texts.Where(t => NoteSequence.Collapse(t.Text).StartsWith(wanted, StringComparison.Ordinal))];
    }

    public void Remove(PrintedNameText text) => _texts.Remove(text);
}
