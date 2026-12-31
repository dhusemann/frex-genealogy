namespace Genealogy.Dna.TreeBuilder;

/// <summary>Synthetic demo data ONLY — invented kits, no real people.
/// Cluster A: three matches sharing matches with home (2C-range).
/// Cluster B: two closer matches. Plus one distant 12 cM singleton that
/// lands in the general PossibleOnly tier (low cM, no shared matches).</summary>
public static class SyntheticSample
{
    public static readonly Guid Home = Guid.Parse("00000000-0000-4000-8000-000000000001");
    public static readonly Guid MatchA1 = Guid.Parse("00000000-0000-4000-8000-0000000000a1");
    public static readonly Guid MatchA2 = Guid.Parse("00000000-0000-4000-8000-0000000000a2");
    public static readonly Guid MatchA3 = Guid.Parse("00000000-0000-4000-8000-0000000000a3");
    public static readonly Guid MatchB1 = Guid.Parse("00000000-0000-4000-8000-0000000000b1");
    public static readonly Guid MatchB2 = Guid.Parse("00000000-0000-4000-8000-0000000000b2");
    public static readonly Guid Distant = Guid.Parse("00000000-0000-4000-8000-0000000000d1");

    public static DnaObservationSet Build() => new(
        Kits:
        [
            new(Home, "Home Kit (synthetic)", DnaService.Ancestry, IsHomeKit: true),
            new(MatchA1, "Synthetic A1", DnaService.Ancestry),
            new(MatchA2, "Synthetic A2", DnaService.Ancestry),
            new(MatchA3, "Synthetic A3", DnaService.Ancestry),
            new(MatchB1, "Synthetic B1", DnaService.Ancestry),
            new(MatchB2, "Synthetic B2", DnaService.Ancestry),
            new(Distant, "Synthetic Distant", DnaService.Ancestry),
        ],
        Matches:
        [
            new(Home, MatchA1, 229, 12, DnaService.Ancestry, 41),
            new(Home, MatchA2, 210, 10, DnaService.Ancestry, 38),
            new(Home, MatchA3, 180, 9, DnaService.Ancestry, 33),
            new(MatchA1, MatchA2, 240, 11, DnaService.Ancestry),
            new(MatchA1, MatchA3, 195, 9, DnaService.Ancestry),
            new(MatchA2, MatchA3, 205, 10, DnaService.Ancestry),
            new(Home, MatchB1, 866, 28, DnaService.Ancestry, 72),
            new(Home, MatchB2, 790, 25, DnaService.Ancestry, 66),
            new(MatchB1, MatchB2, 850, 27, DnaService.Ancestry),
            new(Home, Distant, 12, 1, DnaService.Ancestry, 12),
        ],
        SharedMatches:
        [
            new(MatchA1, MatchA2, 240, 11),
            new(MatchB1, MatchB2, 850, 27),
        ]);
}
