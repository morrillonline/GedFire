using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Names a person for display, linking to their own page when they have one other than the current one.</summary>
internal sealed class PersonLinks(FamilyUrlResolver urls)
{
    // A wife (when wifeOf is given) is named with her earlier married names; a husband by his own.
    public string FullnameHtml(GedIndividual person, string currentUrl, GedIndividual? wifeOf)
    {
        string fullname = wifeOf != null
            ? person.Wifename(wifeOf)
            : (person.Title.Length > 0
                ? person.Title + " " + person.FirstMiddle() + " " + person.LastName
                : person.FirstMiddle() + " " + person.LastName);

        string url = urls.IndividualUrl(person);
        if (url.Length == 0 || url == currentUrl) return Escape(fullname);
        return "<a href=\"" + EscapeAttribute(url) + "\">" + Escape(fullname) + "</a>";
    }

    public string SpouseNameHtml(GedIndividual person, GedIndividual spouse, string currentUrl) =>
        spouse.IsMale ? FullnameHtml(spouse, currentUrl, null) : FullnameHtml(spouse, currentUrl, person);
}
