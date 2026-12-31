// Assertion workbench (project author, 2026-12-31): a person has ONE birth
// date and ONE death date; evidence determines which assertion is the
// current working conclusion. The top-level card shows only that
// conclusion per predicate; assertions, conflicts, negative evidence
// and DNA alignment live underneath in the workbench. Nothing is
// deleted when it loses — a losing assertion stays, scored, cited.
namespace Genealogy.Graph.Workbench;

public enum AssertionPredicate { BirthDate, DeathDate, BirthPlace, DeathPlace, Parents, Spouse, MarriageDate, MarriagePlace, Name, Other }
public enum EvidenceKind { PrimaryRecord, SecondaryRecord, OnlineTree, DnaAlignment, DnaNonAlignment, FanCluster, Cemetery, NegativeEvidence, OralHistory }
public enum ConclusionStrength { Unresolved, Weak, Possible, Probable, Proven }

public sealed record Assertion(
    Guid Id, string PersonId, AssertionPredicate Predicate, string Value,
    string Citation, string AssertedBy, EvidenceKind Evidence,
    double Confidence, string? Note = null)
{
    /// <summary>Place-database GUID for place predicates.</summary>
    public Guid? PlaceGuid { get; init; }
    public static Assertion New(string personId, AssertionPredicate p, string value,
        string citation, string assertedBy, EvidenceKind evidence, double confidence, string? note = null)
        => new(Guid.NewGuid(), personId, p, value, citation, assertedBy, evidence,
               Math.Clamp(confidence, 0, 1), note);
}

/// <summary>Searched, not found — counts only when the record should exist there.</summary>
public sealed record NegativeEvidence(
    Guid Id, string PersonId, AssertionPredicate Predicate, string AgainstValue,
    string SearchedWhat, string Repository, DateOnly SearchedOn,
    string ExpectedIfTrue, double Thoroughness, string SearchedBy)
{
    public static NegativeEvidence New(string personId, AssertionPredicate p, string against,
        string what, string repo, DateOnly on, string expected, double thoroughness, string by)
        => new(Guid.NewGuid(), personId, p, against, what, repo, on, expected,
               Math.Clamp(thoroughness, 0, 1), by);
}

/// <summary>DNA alignment for/against a hypothesis value. Low-teens cM is weak.</summary>
public sealed record DnaAlignment(
    string PersonId, AssertionPredicate Predicate, string HypothesisValue,
    bool Aligned, int MatchCount, double MinCm, double MaxCm, string Note)
{
    /// <summary>Low-teens cM: direction may hold, individual placement weak.</summary>
    public bool IsWeakLowCm => MaxCm < 20;
    public string Label => !Aligned ? "DNA does not align (negative evidence)"
        : IsWeakLowCm ? "DNA aligns, weak (low cM)" : "DNA aligns";
}

public sealed record ScoredValue(string Value, double Score, IReadOnlyList<string> Reasons);
public sealed record Conclusion(
    AssertionPredicate Predicate, string? Value, ConclusionStrength Strength,
    double Score, double RunnerUpScore, string Rationale, bool HasConflict)
{
    public bool IsSettled => Strength is ConclusionStrength.Probable or ConclusionStrength.Proven;
}

/// <summary>Top-level card: exactly one conclusion per predicate, ever.</summary>
public sealed record PersonCard(
    string PersonId, string DisplayName, bool Living,
    IReadOnlyDictionary<AssertionPredicate, Conclusion> Conclusions)
{
    public string MaskedName => Living ? "Living" : DisplayName;
    public Conclusion? Birth => Conclusions.GetValueOrDefault(AssertionPredicate.BirthDate);
    public Conclusion? Death => Conclusions.GetValueOrDefault(AssertionPredicate.DeathDate);
    public Conclusion? Parents => Conclusions.GetValueOrDefault(AssertionPredicate.Parents);
}

public sealed class AssertionWorkbench
{
    private readonly List<Assertion> _assertions = [];
    private readonly List<NegativeEvidence> _negative = [];
    private readonly List<DnaAlignment> _dna = [];

    public IReadOnlyList<Assertion> Assertions => _assertions;
    public IReadOnlyList<NegativeEvidence> Negative => _negative;
    public IReadOnlyList<DnaAlignment> Dna => _dna;

    public void Add(Assertion a) => _assertions.Add(a);
    public void Add(NegativeEvidence n) => _negative.Add(n);
    public void Add(DnaAlignment d) => _dna.Add(d);

    private static double EvidenceWeight(EvidenceKind e) => e switch
    {
        EvidenceKind.PrimaryRecord => 3.0,
        EvidenceKind.DnaAlignment => 2.5,
        EvidenceKind.Cemetery => 2.0,
        EvidenceKind.FanCluster => 1.5,
        EvidenceKind.SecondaryRecord => 1.5,
        EvidenceKind.OralHistory => 0.5,
        EvidenceKind.OnlineTree => 0.25, // common acceptance is not evidence
        _ => 0.5,
    };

    /// <summary>Transparent scoring: every point carries its reason.</summary>
    public IReadOnlyList<ScoredValue> Score(string personId, AssertionPredicate predicate)
    {
        var scores = new Dictionary<string, (double Score, List<string> Reasons)>(StringComparer.OrdinalIgnoreCase);
        void Bump(string value, double delta, string reason)
        {
            var cur = scores.GetValueOrDefault(value);
            cur.Reasons ??= [];
            cur.Reasons.Add($"{delta:+0.00;-0.00} {reason}");
            scores[value] = (cur.Score + delta, cur.Reasons);
        }
        var fanTotal = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in _assertions.Where(a => a.PersonId == personId && a.Predicate == predicate))
        {
            var delta = EvidenceWeight(a.Evidence) * a.Confidence;
            if (a.Evidence is EvidenceKind.FanCluster or EvidenceKind.Cemetery)
            {
                // Cluster evidence corroborates; it cannot stack to proof.
                var used = fanTotal.GetValueOrDefault(a.Value);
                delta = Math.Max(0, Math.Min(delta, 2.0 - used));
                fanTotal[a.Value] = used + delta;
            }
            Bump(a.Value, delta,
                $"{a.Evidence} assertion by {a.AssertedBy}: {a.Citation}");
        }
        foreach (var n in _negative.Where(n => n.PersonId == personId && n.Predicate == predicate))
            Bump(n.AgainstValue, -2.0 * n.Thoroughness,
                $"negative evidence: searched {n.SearchedWhat} at {n.Repository} {n.SearchedOn:yyyy-MM-dd}; expected if true: {n.ExpectedIfTrue}");
        foreach (var d in _dna.Where(d => d.PersonId == personId && d.Predicate == predicate))
        {
            // Aligned DNA supports; non-alignment is negative evidence.
            // Low-cM alignment is capped weak; non-alignment is not capped.
            var delta = !d.Aligned ? -2.5
                : d.IsWeakLowCm ? Math.Min(0.75, 0.15 * d.MatchCount)
                : Math.Min(3.0, 0.5 + 0.25 * d.MatchCount);
            Bump(d.HypothesisValue, delta,
                $"{d.Label}: {d.MatchCount} matches {d.MinCm:0}-{d.MaxCm:0} cM. {d.Note}");
        }
        return scores.Select(kv => new ScoredValue(kv.Key, Math.Round(kv.Value.Score, 3), kv.Value.Reasons))
            .OrderByDescending(s => s.Score).ToList();
    }

    public Conclusion Conclude(string personId, AssertionPredicate predicate)
    {
        var scored = Score(personId, predicate);
        if (scored.Count == 0)
            return new Conclusion(predicate, null, ConclusionStrength.Unresolved, 0, 0,
                "No assertions yet.", false);
        var top = scored[0];
        var runner = scored.Count > 1 ? scored[1].Score : 0;
        var margin = top.Score - runner;
        var strength = top.Score <= 0 ? ConclusionStrength.Unresolved
            : top.Score >= 6 && margin >= 3 ? ConclusionStrength.Proven
            : top.Score >= 3.5 && margin >= 1.5 ? ConclusionStrength.Probable
            : top.Score >= 1.5 ? ConclusionStrength.Possible
            : ConclusionStrength.Weak;
        return new Conclusion(predicate, top.Value, strength, top.Score, runner,
            string.Join("; ", top.Reasons), scored.Count > 1);
    }

    /// <summary>One card, one birth, one death — conflicts stay below.</summary>
    public PersonCard Card(string personId, string displayName, bool living = false)
    {
        var conclusions = Enum.GetValues<AssertionPredicate>()
            .Select(p => Conclude(personId, p))
            .Where(c => c.Value is not null)
            .ToDictionary(c => c.Predicate);
        return new PersonCard(personId, displayName, living, conclusions);
    }

    public IReadOnlyList<(AssertionPredicate Predicate, IReadOnlyList<ScoredValue> Values)> Conflicts(string personId)
        => Enum.GetValues<AssertionPredicate>()
            .Select(p => (p, Score(personId, p)))
            .Where(x => x.Item2.Count > 1)
            .Select(x => (x.p, x.Item2)).ToList();
}
