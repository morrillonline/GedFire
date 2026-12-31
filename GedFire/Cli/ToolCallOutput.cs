using System.Text;

namespace GedFire.Cli;

/// <summary>
/// Where a tool call's result goes. A new file is created before the call, so a bad path fails first; a replaced one is
/// left alone until <see cref="Commit"/>, because the tool may read it.
/// </summary>
internal sealed class ToolCallOutput : IDisposable
{
    static readonly UTF8Encoding Utf8 = new(false);

    readonly TextWriter _owned;
    readonly string? _replaced;

    ToolCallOutput(TextWriter writer, TextWriter owned, string? replaced) => (Writer, _owned, _replaced) = (writer, owned, replaced);

    public TextWriter Writer { get; }

    /// <param name="path">The --out value; null or "-" for standard output.</param>
    public static ToolCallOutput Open(string? path, bool overwrite, TextWriter standard)
    {
        if (path is null or "-") return new(standard, TextWriter.Null, null);
        if (File.Exists(path))
        {
            if (!overwrite)
                throw new IOException($"--out {Path.GetFullPath(path)} already exists and was left as it was; add --overwrite to replace it.");
            var held = new StringWriter();
            return new(held, held, path);
        }
        var file = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write), Utf8);
        return new(file, file, null);
    }

    public void Commit()
    {
        if (_replaced is not null) File.WriteAllText(_replaced, Writer.ToString(), Utf8);
    }

    public void Dispose() => _owned.Dispose();
}
