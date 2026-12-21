namespace GedFire.Cli;

// ---------------------------------------------------------------------------
// Names the GEDCOM `gedfire mcp` serves: the --input path when given, else
// master.ged in the project folder that CLAUDE_PROJECT_DIR names. The working
// folder is never a default.
// ---------------------------------------------------------------------------

public sealed record McpInput
{
    public const string ProjectDirVariable = "CLAUDE_PROJECT_DIR";
    public const string TreeFileName = "master.ged";

    McpInput(string? path, string? error, bool needsUsage)
    {
        Path = path;
        Error = error;
        NeedsUsage = needsUsage;
    }

    /// <summary>The GEDCOM path to serve, or null when <see cref="Error"/> explains why there is none.</summary>
    public string? Path { get; }

    public string? Error { get; }

    /// <summary>True when the refusal should follow the command's usage line.</summary>
    public bool NeedsUsage { get; }

    /// <param name="input">The --input value, or null when the option was not given.</param>
    /// <param name="environment">Reads an environment variable, returning null when it is not set.</param>
    public static McpInput Resolve(string? input, Func<string, string?> environment)
    {
        if (input is not null) return new(input, null, false);

        string? projectDir = environment(ProjectDirVariable);
        if (string.IsNullOrEmpty(projectDir))
            return new(null, $"--input was not given and {ProjectDirVariable} is not set.", true);

        if (!System.IO.Path.IsPathFullyQualified(projectDir))
            return new(null, $"{ProjectDirVariable} must be an absolute path to a folder: {projectDir}", false);

        if (!Directory.Exists(projectDir))
            return new(null, $"{ProjectDirVariable} names no existing folder: {projectDir}", false);

        return new(System.IO.Path.Combine(projectDir, TreeFileName), null, false);
    }
}
