namespace GedCore.Validate.Evidence;

/// <summary>One evidence check: reads the context and reports what it finds.</summary>
internal interface IEvidenceRule
{
    void Check(EvidenceContext context, EvidenceReport report);
}
