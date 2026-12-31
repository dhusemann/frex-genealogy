namespace Genealogy.Dna.TreeBuilder;

/// <summary>One cM-consistent relationship possibility. Generations are the
/// steps from each person up to the MRCA couple (e.g. 2nd cousins: 3 and 3;
/// 1C1R: 2 and 3, direction unknown blind).</summary>
public sealed record RelationshipCandidate(
    string Name,
    double MinCentimorgans,
    double MaxCentimorgans,
    double AverageCentimorgans,
    int GenerationsFromA,
    int GenerationsFromB,
    bool IsHalf = false)
{
    /// <summary>0..1 fit of an observed cM to this relationship (log-distance
    /// from the average, so 20 vs 40 cM matters as much as 400 vs 800).</summary>
    public double Fit(double cm)
    {
        if (cm < MinCentimorgans || cm > MaxCentimorgans) return 0;
        var ratio = Math.Abs(Math.Log(Math.Max(cm, 1) / AverageCentimorgans));
        return Math.Max(0.05, 1.0 - ratio / Math.Log(4));
    }
}

/// <summary>Shared-cM relationship ranges (Shared cM Project-style published
/// ranges, rounded). Candidates only — cM alone never proves a relationship;
/// every candidate stays a proposal for review.</summary>
public static class RelationshipRanges
{
    public static readonly IReadOnlyList<RelationshipCandidate> All =
    [
        new("Identical twin / same person", 3330, 3720, 3485, 1, 1),
        new("Parent / child", 2376, 3720, 3485, 0, 1),
        new("Full sibling", 1613, 3488, 2613, 1, 1),
        new("Half sibling / avuncular / grandparent", 1160, 2436, 1759, 1, 2, IsHalf: true),
        new("1st cousin", 396, 1397, 866, 2, 2),
        new("Half 1st cousin / 1C1R (half)", 62, 713, 401, 2, 3, IsHalf: true),
        new("1st cousin once removed", 102, 980, 433, 2, 3),
        new("2nd cousin", 41, 592, 229, 3, 3),
        new("Half 2nd cousin", 10, 325, 120, 3, 3, IsHalf: true),
        new("2nd cousin once removed", 14, 353, 122, 3, 4),
        new("3rd cousin", 0, 234, 73, 4, 4),
        new("3rd cousin once removed", 0, 192, 48, 4, 5),
        new("4th cousin", 0, 139, 35, 5, 5),
        new("5th cousin", 0, 117, 25, 6, 6),
        new("6th cousin or more distant", 0, 71, 18, 7, 7),
    ];

    /// <summary>All relationships whose range contains cm, best fit first.</summary>
    public static IReadOnlyList<(RelationshipCandidate Candidate, double Fit)> CandidatesFor(double cm) =>
        All.Select(c => (Candidate: c, Fit: c.Fit(cm)))
           .Where(x => x.Fit > 0)
           .OrderByDescending(x => x.Fit)
           .ToList();
}
