using System.Text.RegularExpressions;
using GedCore.Ged55;
using GedCore.Ged70;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Builds and generates small in-memory sites for the tests of the static-site writers.</summary>
internal static class SiteTestSupport
{
    public const string Template =
        "<html><head><title><insert title></title></head><body><insert body></body></html>";

    public static GedModel Build55(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    public static GedModel Build70(string gedText) => ModelBuilder.Build(Ged70Parser.Parse(gedText));

    /// <summary>Generates the site into a temporary directory and returns each page as file name to content.</summary>
    public static Dictionary<string, string> Generate(GedModel model, string template = Template)
    {
        string dir = Directory.CreateTempSubdirectory("gedfire-site-tests-").FullName;
        try
        {
            new SiteGenerator(model, template).Generate(dir);
            return Directory.GetFiles(dir, "*.html")
                .ToDictionary(p => Path.GetFileName(p)!, p => File.ReadAllText(p));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    public static Dictionary<string, string> Generate55(string gedText) => Generate(Build55(gedText));

    public static Dictionary<string, string> Generate70(string gedText) => Generate(Build70(gedText));

    public static bool IsFamilyPage(KeyValuePair<string, string> file) => !file.Key.StartsWith("index");

    /// <summary>The one family page of a site that writes exactly one.</summary>
    public static string FamilyPage(Dictionary<string, string> files) =>
        files.Single(IsFamilyPage).Value;

    public static string AllHtml(Dictionary<string, string> files) => string.Join("\n", files.Values);

    public static int Count(string text, string value) =>
        (text.Length - text.Replace(value, "").Length) / value.Length;

    public static void AssertNoDanglingLinks(Dictionary<string, string> files)
    {
        var hrefs = new Regex("href=\"([^\"#][^\"]*)\"");
        foreach (var (name, html) in files)
            foreach (Match m in hrefs.Matches(html))
            {
                string target = m.Groups[1].Value;
                if (target.StartsWith("http") || target.StartsWith("../")) continue;
                Assert.True(files.ContainsKey(target),
                    $"{name} links to '{target}', which was not generated");
            }
    }
}
