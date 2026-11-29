namespace GedCore.Validate.Plausibility;

/// <summary>One plausibility check, reporting every finding for one rule family.</summary>
internal interface IPlausibilityRule
{
    void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics);
}
