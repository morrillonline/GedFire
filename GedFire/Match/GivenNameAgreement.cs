using GedCore.Matching;
using GedFire.Gen;

namespace GedFire.Match;

/// <summary>
/// Whether a tree person bears the record person's first given name: "same" when the two are equal once case and
/// punctuation are folded, one is an initial or a shortened prefix of the other, or they are documented nicknames
/// of one another; otherwise "near".
/// </summary>
public sealed class GivenNameAgreement(NicknameDirectory nicknames)
{
    public const string Same = "same";
    public const string Near = "near";

    public string Of(string recordName, GedIndividual tree)
    {
        string record = FirstToken(PersonMatchCore.SplitQuery(recordName).Given);
        string held = FirstToken(PersonNameNormalizer.Normalize(tree.FirstMiddle()));
        return Agree(record, held, tree.SexRecorded ? tree.IsMale : null) ? Same : Near;
    }

    bool Agree(string record, string held, bool? isMale)
    {
        if (UnknownName.IsPlaceholder(record) || UnknownName.IsPlaceholder(held)) return false;
        return record == held || Shortens(record, held) || Shortens(held, record) || nicknames.AreEquivalent(record, held, isMale);
    }

    // An initial is the shortest prefix: M for Moses, as Fred is for Frederick.
    static bool Shortens(string shortForm, string full) =>
        shortForm.Length < full.Length && full.StartsWith(shortForm, StringComparison.Ordinal);

    static string FirstToken(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? first : "";
}
