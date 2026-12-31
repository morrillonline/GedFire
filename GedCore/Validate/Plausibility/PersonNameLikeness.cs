using GedCore.Matching;

namespace GedCore.Validate.Plausibility;

/// <summary>Whether two people's names are near enough to be one: one surname, and first given names that are one name.</summary>
internal static class PersonNameLikeness
{
    static readonly Lazy<NicknameDirectory> Nicknames = new(NicknameDirectory.LoadEmbedded);

    public static bool NearSame(GedRecord person, GedRecord other)
    {
        var (given, surname) = Parts(person);
        var (otherGiven, otherSurname) = Parts(other);
        if (surname != otherSurname || UnknownName.IsPlaceholder(surname)
            || UnknownName.IsPlaceholder(given) || UnknownName.IsPlaceholder(otherGiven)) return false;
        bool male = person.FirstChild("SEX")?.Value == "M";
        return NameAgreement.SameGivenName(given, otherGiven) || Nicknames.Value.AreEquivalent(given, otherGiven, male);
    }

    static (string Given, string Surname) Parts(GedRecord person)
    {
        var (given, surname) = GedNamePayload.Split(person.FirstChild("NAME")?.Value);
        return (PersonNameNormalizer.Normalize(given).Split(' ')[0], PersonNameNormalizer.Normalize(surname));
    }
}
