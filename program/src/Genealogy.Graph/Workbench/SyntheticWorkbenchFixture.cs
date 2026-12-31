// SYNTHETIC worked example: Elias Nathan Hartwell (invented names) (project author, 2026-12-31): the
// Hartwell/Ashford line was built blind, backtracking cousin DNA
// matches; Ancestry trees were inconsistent and started ~90% agreeing
// with an online tree (Mercer). DNA never aligned with Mercer — close on
// occasion — and carries through the next generation at low-teens cM.
// Cedar, Example FAN cluster: Elias/Martha, Linden and Ashfurd/Ashford
// marriages 1845-1847, 1850 census Elias p.395, Linden p.396.
// Cemetery rows here are SYNTHETIC demo data, labelled as such.
namespace Genealogy.Graph.Workbench;

public static class SyntheticWorkbenchFixture
{
    public const string Elias = "elias-nathan-hartwell";
    public const string AshfordParents = "William Smith Hartwell + Rebecca Ashford";
    public const string MercerParents = "John Hartwell + Elizabeth Mercer";

    public static (AssertionWorkbench Workbench, FanCluster Fan, CemeteryRegister Cemetery) Build()
    {
        var wb = new AssertionWorkbench();
        // One birth, one death — assertions underneath.
        wb.Add(Assertion.New(Elias, AssertionPredicate.BirthDate, "abt 1824",
            "Tree/census age evidence", "Project author", EvidenceKind.SecondaryRecord, 0.7));
        wb.Add(Assertion.New(Elias, AssertionPredicate.DeathDate, "1880",
            "Tree evidence", "Project author", EvidenceKind.SecondaryRecord, 0.7));
        // Parents: DNA-backtracked Ashford vs common-acceptance Mercer.
        wb.Add(Assertion.New(Elias, AssertionPredicate.Parents, AshfordParents,
            "Built blind backtracking cousin DNA matches; Cedar FAN cluster",
            "Project author", EvidenceKind.DnaAlignment, 0.9));
        wb.Add(Assertion.New(Elias, AssertionPredicate.Parents, MercerParents,
            "Online-tree preferred line; Ancestry trees inconsistent, ~90% agreeing at start",
            "Online-tree contributors", EvidenceKind.OnlineTree, 0.8));
        // Marriage: 1845 working conclusion vs 1862 conflicting assertion.
        wb.Add(Assertion.New(Elias, AssertionPredicate.MarriageDate, "8 Mar 1845, Cedar, Example, USA",
            "Cedar County marriage record: Martha Ann Linden m. Elias Hartwell",
            "County record", EvidenceKind.PrimaryRecord, 0.95));
        wb.Add(Assertion.New(Elias, AssertionPredicate.MarriageDate, "abt 1862, Sample, Example, USA",
            "Online-tree displayed marriage; creates child b.1861 anomaly",
            "Online-tree contributors", EvidenceKind.OnlineTree, 0.6));
        // DNA alignment / non-alignment.
        wb.Add(new DnaAlignment(Elias, AssertionPredicate.Parents, AshfordParents,
            Aligned: true, MatchCount: 12, MinCm: 11, MaxCm: 18,
            "Carries through next generation; most matches low teens — weak individually."));
        wb.Add(new DnaAlignment(Elias, AssertionPredicate.Parents, MercerParents,
            Aligned: false, MatchCount: 0, MinCm: 0, MaxCm: 0,
            "Could never get DNA matches to align with Mercer; real close on occasion."));
        wb.Add(NegativeEvidence.New(Elias, AssertionPredicate.Parents, MercerParents,
            "Mercer-line cousin matches aligning with Hartwell descent",
            "Ancestry DNA matches (blind backtracking)", new DateOnly(2026, 12, 31),
            "Aligned Mercer cousins if Mercer were Elias's parents", 0.8, "Project author"));

        var fan = new FanCluster();
        fan.Add(new FanLink(Elias, "martha-ann-linden", "Martha Ann Linden", FanRelation.HouseholdMember,
            "Cedar, Example, USA", 1845, 1880, "Marriage 8 Mar 1845 Cedar County", 0.95));
        fan.Add(new FanLink(Elias, "mahlon-linden", "Mahlon Linden", FanRelation.Neighbor,
            "Cedar, Example, USA", 1850, 1850, "1850 census p.396 next to Elias p.395; m. Mary Ann Ashford 11 Mar 1847 Cedar", 0.85));
        fan.Add(new FanLink(Elias, "eliza-linden", "Eliza Linden Ashfurd", FanRelation.Associate,
            "Cedar, Example, USA", 1846, 1846, "Eliza Linden m. Fletcher Ashfurd 9 Apr 1846 Cedar County", 0.8));
        fan.Add(new FanLink(Elias, "mary-ann-ashford", "Mary Ann Ashford Linden", FanRelation.Associate,
            "Cedar, Example, USA", 1847, 1847, "Malon Linden m. Mary Ann Ashford 11 Mar 1847 Cedar County", 0.8));
        fan.Add(new FanLink(Elias, "fletcher-ashfurd", "Fletcher Ashfurd", FanRelation.Neighbor,
            "Cedar, Example, USA", 1846, 1850, "Ashfurd/Ashford same county as Elias and Martha, 1850 census era", 0.75));
        foreach (var a in fan.AsAssertions(Elias, AssertionPredicate.Parents, AshfordParents))
            wb.Add(a);

        // Synthetic cemetery demo — invented people/plots, not Elias's.
        var cemetery = new CemeteryRegister();
        cemetery.Add(new Burial("synthetic-a", "Synthetic A", "Synthetic Cemetery", "B", "12", 1, "MON-1", "Sexton book 1 p.4 (synthetic)", "Synthetic A", 1901));
        cemetery.Add(new Burial("synthetic-b", "Synthetic B", "Synthetic Cemetery", "B", "12", 2, "MON-1", "Sexton book 1 p.4 (synthetic)", "Synthetic A", 1905));
        cemetery.Add(new Burial("synthetic-c", "Synthetic C", "Synthetic Cemetery", "B", "13", 3, null, null, null, 1910));
        cemetery.Add(new Burial("synthetic-d", "Synthetic D", "Synthetic Cemetery", "C", "1", 1, null, null, null, 1920));
        return (wb, fan, cemetery);
    }
}
