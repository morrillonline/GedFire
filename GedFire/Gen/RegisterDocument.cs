using System.Text.RegularExpressions;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// A family's Register sketch as a document of its own: one self-contained HTML5 page holding the sketch a family page
/// prints with Print Document, written by the same writer, with its styles applied on screen and no script, print
/// buttons, or outside style sheet, font or image. A link to another family's page keeps only its text.
/// </summary>
public static partial class RegisterDocument
{
    /// <summary>The spouse a family's page, and so its sketch, is written about: the husband, else the wife.</summary>
    public static GedIndividual? Anchor(GedFamily family) => family.Husband ?? family.Wife;

    /// <param name="subject">The husband or wife whose sketch it is.</param>
    public static string Write(GedFamily family, GedIndividual subject)
    {
        var urls = new FamilyUrlResolver();
        var sources = new SourceWriter();
        var register = new RegisterWriter(new FactWriter(sources), sources, new NoteWriter(sources), urls);
        string sketch = PageLink().Replace(register.Sketch(subject, family, urls.FamilyUrl(family)), "$1");

        return "<!DOCTYPE html>\r\n<html lang=\"en\">\r\n<head>\r\n<meta charset=\"utf-8\">\r\n" +
               "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\r\n" +
               "<title>" + Escape(family.Description()) + "</title>\r\n" +
               "<style>\r\nbody{max-width:44em;margin:2em auto;padding:0 1em;background:#fff}\r\n" +
               PrintControls.RegisterStyles.ReplaceLineEndings("\r\n") + "\r\n</style>\r\n</head>\r\n<body>\r\n" +
               sketch + "</body>\r\n</html>\r\n";
    }

    // A link that leaves the sketch for another page; a note's own link within it starts with "#".
    [GeneratedRegex("<a\\s[^>]*href=\"(?!#)[^\"]*\"[^>]*>(.*?)</a>", RegexOptions.Singleline)]
    private static partial Regex PageLink();
}
