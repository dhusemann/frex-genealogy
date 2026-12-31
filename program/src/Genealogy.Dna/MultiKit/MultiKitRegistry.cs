// Multi-kit person linking (project author, 2026-12-28).
// One person may hold several TESTED kits across services
// (Ancestry / MyHeritage / FTDNA / 23andMe / GEDmatch). Kits stay
// GUID-keyed and are NEVER merged: linking groups kits under a person,
// every GUID and every observation is retained.
//
// the project author's rule: never merge/link kits by name alone. Same name =
// different kits until either (a) a human explicitly confirms the link,
// or (b) cMs match almost identically across the SAME combination of
// counterpart kits/people. A ~3,400 cM direct match between two kits is
// a duplicate-kit OR identical-twin warning, never proof of one person.
using Genealogy.Dna.Reconstruction;
using Genealogy.Dna.TreeBuilder;

namespace Genealogy.Dna.MultiKit;

/// <summary>How a kit-to-person link was established.</summary>
public enum KitLinkBasis
{
    /// <summary>A human said these kits are the same person.</summary>
    ExplicitConfirmation,

    /// <summary>cMs near-identical across the same counterpart combination.</summary>
    NearIdenticalCmCombination,
}

public enum KitLinkState
{
    /// <summary>Evidence gathered; needs explicit confirmation before linking.</summary>
    NeedsConfirmation,

    /// <summary>Evidence meets the near-identical-combination rule; may auto-link.</summary>
    EligibleToAutoLink,

    /// <summary>Evidence says these are NOT the same person (e.g. they match
    /// each other at cousin level), or a human rejected the link.</summary>
    Blocked,
}

/// <summary>One tested kit held by a person. GUID is the identity.</summary>
public sealed record PersonKit(
    Guid KitId,
    string KitName,
    DnaService Service,
    bool IsPrimary,
    KitLinkBasis LinkBasis,
    string? LinkNote = null)
{
    /// <summary>Short service badge for UI/tree cards.</summary>
    public string ServiceBadge => Service switch
    {
        DnaService.Ancestry => "Ancestry",
        DnaService.MyHeritage => "MyHeritage",
        DnaService.FamilyTreeDna => "FTDNA",
        DnaService.TwentyThreeAndMe => "23andMe",
        DnaService.Gedmatch => "GEDmatch",
        _ => "Unknown service",
    };
}

/// <summary>A person and all their tested kits, plus (separately) their
/// reconstructed virtual kit if one is building. The reconstructed kit is
/// never in <see cref="Kits"/>, never primary, never presented as tested.</summary>
public sealed class PersonKitGroup
{
    internal PersonKitGroup(Guid personId, string displayName) =>
        (PersonId, DisplayName) = (personId, displayName);

    public Guid PersonId { get; }
    public string DisplayName { get; internal set; }
    public List<PersonKit> Kits { get; } = [];
    public List<string> Warnings { get; } = [];

    /// <summary>Virtual kit building from descendants. Separate from tested
    /// kits by construction; see docs/reconstructed-kits.md.</summary>
    public ReconstructedKit? ReconstructedKit { get; internal set; }

    public PersonKit? PrimaryKit => Kits.FirstOrDefault(k => k.IsPrimary) ?? Kits.FirstOrDefault();
    public bool IsMultiKit => Kits.Count > 1;
    public IReadOnlyList<DnaService> Services =>
        Kits.Select(k => k.Service).Distinct().ToList();
}

/// <summary>Evidence for/against two kits being the same person.</summary>
public sealed record KitLinkProposal(
    Guid KitAId,
    Guid KitBId,
    KitLinkState State,
    IReadOnlyList<string> Evidence,
    IReadOnlyList<string> Warnings,
    int CommonCounterparts,
    int NearIdenticalCounterparts);

/// <summary>All match observations between two PEOPLE (grouped across their
/// kits/services). Observations are retained individually — cross-service
/// cMs are never averaged (services scale differently); the representative
/// is the primary-kit observation when present, else the highest cM.</summary>
public sealed record PersonMatchGroup(
    string PersonAKey,
    string PersonBKey,
    string PersonALabel,
    string PersonBLabel,
    IReadOnlyList<MatchObservation> Observations,
    MatchObservation Representative)
{
    public double BestCentimorgans => Observations.Max(o => o.SharedCentimorgans);
    public IReadOnlyList<DnaService> Services =>
        Observations.Select(o => o.Service).Distinct().ToList();
}

/// <summary>
/// Registry of persons and their tested kits. Linking is the only way two
/// kits become one person; there is deliberately no name-based merge.
/// </summary>
public sealed class MultiKitRegistry
{
    /// <summary>Direct cM at/above which two kits look like a duplicate test
    /// or identical twins (~3,400 cM full autosomal sharing).</summary>
    public const double DuplicateOrIdenticalTwinCm = 3000;

    /// <summary>Minimum common counterparts for the near-identical rule.</summary>
    public const int MinimumCommonCounterparts = 2;

    private readonly Dictionary<Guid, KitObservation> _kits = [];
    private readonly Dictionary<Guid, PersonKitGroup> _people = [];
    private readonly Dictionary<Guid, Guid> _personOfKit = [];

    public IReadOnlyCollection<PersonKitGroup> People => _people.Values;
    public IReadOnlyCollection<KitObservation> Kits => _kits.Values;

    public void RegisterKit(KitObservation kit)
    {
        // First registration wins; a GUID never silently changes name/service.
        _kits.TryAdd(kit.KitId, kit);
    }

    public void RegisterKits(IEnumerable<KitObservation> kits)
    {
        foreach (var kit in kits) RegisterKit(kit);
    }

    public PersonKitGroup? PersonOfKit(Guid kitId) =>
        _personOfKit.TryGetValue(kitId, out var personId) ? _people[personId] : null;

    public PersonKitGroup? Person(Guid personId) =>
        _people.TryGetValue(personId, out var group) ? group : null;

    /// <summary>Create a person holding one kit, explicitly confirmed.
    /// This is the normal entry point: a human asserts kit = person.</summary>
    public PersonKitGroup CreatePerson(string displayName, Guid kitId,
        string? note = null, Guid? personId = null)
    {
        var kit = RequireKit(kitId);
        if (PersonOfKit(kitId) is { } existing)
            throw new InvalidOperationException(
                $"Kit {kitId:D} already belongs to '{existing.DisplayName}'; unlink is a reviewed edit, not a silent move.");
        var group = new PersonKitGroup(personId ?? Guid.NewGuid(), displayName);
        group.Kits.Add(new PersonKit(kit.KitId, kit.KitName, kit.Service,
            IsPrimary: true, KitLinkBasis.ExplicitConfirmation, note));
        _people[group.PersonId] = group;
        _personOfKit[kitId] = group.PersonId;
        return group;
    }

    /// <summary>Create a person with no tested kit yet (e.g. only a
    /// reconstructed virtual kit building from descendants).</summary>
    public PersonKitGroup CreatePersonWithoutKit(string displayName, Guid? personId = null)
    {
        var group = new PersonKitGroup(personId ?? Guid.NewGuid(), displayName);
        _people[group.PersonId] = group;
        return group;
    }

    /// <summary>Explicit human confirmation: attach a kit to an existing
    /// person. Name similarity is never consulted here — the confirmation
    /// IS the evidence, and who/why belongs in <paramref name="note"/>.</summary>
    public PersonKitGroup LinkKitExplicit(Guid personId, Guid kitId, string note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(note);
        var group = Person(personId)
            ?? throw new ArgumentException($"Unknown person {personId:D}.", nameof(personId));
        return Attach(group, kitId, KitLinkBasis.ExplicitConfirmation, note);
    }

    /// <summary>
    /// Evaluate whether two kits could be the same person from match
    /// evidence. Name equality is noted but counts for nothing.
    /// EligibleToAutoLink requires cMs near-identical (within max(3 cM, 3%),
    /// segment counts within 1 when both known) to at least
    /// <see cref="MinimumCommonCounterparts"/> of the SAME counterpart kits,
    /// with no counterpart disagreeing. A direct cousin-level match between
    /// the kits blocks the link (same person does not match themselves at
    /// 800 cM); a direct ~3,400 cM match warns duplicate/identical-twin
    /// and still needs explicit confirmation.
    /// </summary>
    public KitLinkProposal EvaluateCandidate(Guid kitAId, Guid kitBId,
        DnaObservationSet observations)
    {
        var a = RequireKit(kitAId);
        var b = RequireKit(kitBId);
        var evidence = new List<string>();
        var warnings = new List<string>();

        if (kitAId == kitBId)
            return new(kitAId, kitBId, KitLinkState.Blocked,
                ["Same GUID — already the same kit, nothing to link."], warnings, 0, 0);

        if (string.Equals(a.KitName, b.KitName, StringComparison.OrdinalIgnoreCase))
            evidence.Add($"Same kit name '{a.KitName}' — noted only; name alone never links kits.");
        if (a.Service != DnaService.Unknown && a.Service == b.Service)
            warnings.Add($"Both kits are on {a.Service}: duplicate tests on one service are possible; confirm which is current.");

        var direct = observations.BestMatch(kitAId, kitBId);
        if (direct is not null && direct.SharedCentimorgans >= DuplicateOrIdenticalTwinCm)
        {
            warnings.Add(
                $"Direct match {direct.SharedCentimorgans:0} cM: duplicate kit OR identical twins. " +
                "Identical twins are two people — do not link without explicit confirmation of which it is.");
            return new(kitAId, kitBId, KitLinkState.NeedsConfirmation,
                evidence, warnings, 0, 0);
        }
        if (direct is not null && direct.SharedCentimorgans >= 20)
        {
            evidence.Add(
                $"Kits match each other at {direct.SharedCentimorgans:0} cM — relatives, not one person.");
            return new(kitAId, kitBId, KitLinkState.Blocked, evidence, warnings, 0, 0);
        }

        // Same combination: counterpart kits BOTH candidates match.
        var matchesA = CounterpartMatches(kitAId, observations);
        var matchesB = CounterpartMatches(kitBId, observations);
        var common = matchesA.Keys.Intersect(matchesB.Keys)
            .Where(id => id != kitAId && id != kitBId).ToList();
        var nearIdentical = 0;
        var disagreeing = 0;
        foreach (var counterpart in common)
        {
            var ma = matchesA[counterpart];
            var mb = matchesB[counterpart];
            var tolerance = Math.Max(3, 0.03 * Math.Max(ma.SharedCentimorgans, mb.SharedCentimorgans));
            var cmClose = Math.Abs(ma.SharedCentimorgans - mb.SharedCentimorgans) <= tolerance;
            var segClose = ma.SegmentCount == 0 || mb.SegmentCount == 0
                || Math.Abs(ma.SegmentCount - mb.SegmentCount) <= 1;
            var name = observations.NameOf(counterpart);
            if (cmClose && segClose)
            {
                nearIdentical++;
                evidence.Add(
                    $"Near-identical to {name}: {ma.SharedCentimorgans:0.#} cM/{ma.SegmentCount} seg vs " +
                    $"{mb.SharedCentimorgans:0.#} cM/{mb.SegmentCount} seg.");
            }
            else
            {
                disagreeing++;
                evidence.Add(
                    $"Disagrees on {name}: {ma.SharedCentimorgans:0.#} cM/{ma.SegmentCount} seg vs " +
                    $"{mb.SharedCentimorgans:0.#} cM/{mb.SegmentCount} seg — not the same combination pattern.");
            }
        }

        if (common.Count == 0)
            evidence.Add("No common counterpart kits observed; nothing to compare.");

        var eligible = nearIdentical >= MinimumCommonCounterparts && disagreeing == 0;
        return new(kitAId, kitBId,
            eligible ? KitLinkState.EligibleToAutoLink : KitLinkState.NeedsConfirmation,
            evidence, warnings, common.Count, nearIdentical);
    }

    /// <summary>Link two kits as one person ONLY if the near-identical-
    /// combination rule is met. Returns null (and links nothing) otherwise;
    /// the proposal explains why. Creates/merges person groups as needed —
    /// GUIDs and observations are retained, never merged away.</summary>
    public PersonKitGroup? TryAutoLink(Guid kitAId, Guid kitBId,
        DnaObservationSet observations, out KitLinkProposal proposal)
    {
        proposal = EvaluateCandidate(kitAId, kitBId, observations);
        if (proposal.State != KitLinkState.EligibleToAutoLink) return null;

        var note = $"Auto-linked: cMs near-identical across {proposal.NearIdenticalCounterparts} " +
                   "same counterpart kits. " + string.Join(" ", proposal.Evidence);
        var groupA = PersonOfKit(kitAId);
        var groupB = PersonOfKit(kitBId);
        if (groupA is not null && groupB is not null)
        {
            if (groupA.PersonId == groupB.PersonId) return groupA;
            // Merge groups: B's kits move under A, basis/note recorded.
            foreach (var kit in groupB.Kits.ToList())
            {
                groupB.Kits.Remove(kit);
                groupA.Kits.Add(kit with
                {
                    IsPrimary = false,
                    LinkBasis = KitLinkBasis.NearIdenticalCmCombination,
                    LinkNote = note,
                });
                _personOfKit[kit.KitId] = groupA.PersonId;
            }
            if (groupB.ReconstructedKit is not null && groupA.ReconstructedKit is null)
                groupA.ReconstructedKit = groupB.ReconstructedKit;
            groupA.Warnings.AddRange(groupB.Warnings);
            groupA.Warnings.AddRange(proposal.Warnings);
            _people.Remove(groupB.PersonId);
            return groupA;
        }
        if (groupA is not null)
            return Attach(groupA, kitBId, KitLinkBasis.NearIdenticalCmCombination, note, proposal.Warnings);
        if (groupB is not null)
            return Attach(groupB, kitAId, KitLinkBasis.NearIdenticalCmCombination, note, proposal.Warnings);

        var created = CreatePerson(RequireKit(kitAId).KitName, kitAId, note);
        // CreatePerson recorded explicit basis for the first kit; correct it.
        created.Kits[0] = created.Kits[0] with
        {
            LinkBasis = KitLinkBasis.NearIdenticalCmCombination,
        };
        return Attach(created, kitBId, KitLinkBasis.NearIdenticalCmCombination, note, proposal.Warnings);
    }

    /// <summary>Choose the primary tested kit (display/default representative).
    /// A reconstructed kit can never be primary — it is not a tested kit and
    /// is not in the kit list at all.</summary>
    public void SetPrimaryKit(Guid personId, Guid kitId)
    {
        var group = Person(personId)
            ?? throw new ArgumentException($"Unknown person {personId:D}.", nameof(personId));
        if (group.Kits.All(k => k.KitId != kitId))
            throw new ArgumentException(
                $"Kit {kitId:D} is not a tested kit of '{group.DisplayName}' " +
                "(reconstructed/virtual kits cannot be primary).", nameof(kitId));
        for (var i = 0; i < group.Kits.Count; i++)
            group.Kits[i] = group.Kits[i] with { IsPrimary = group.Kits[i].KitId == kitId };
    }

    /// <summary>Attach/start the person's reconstructed virtual kit. Kept
    /// structurally separate from tested kits.</summary>
    public ReconstructedKit EnsureReconstructedKit(Guid personId)
    {
        var group = Person(personId)
            ?? throw new ArgumentException($"Unknown person {personId:D}.", nameof(personId));
        return group.ReconstructedKit ??= new ReconstructedKit { PersonId = personId };
    }

    /// <summary>Stable grouping key for a kit: its person when linked,
    /// else the kit itself (provisional singleton — never name-grouped).</summary>
    public string PersonKeyOfKit(Guid kitId) =>
        PersonOfKit(kitId) is { } group ? $"person:{group.PersonId:D}" : $"kit:{kitId:D}";

    public string LabelOfKit(Guid kitId) =>
        PersonOfKit(kitId)?.DisplayName
        ?? (_kits.TryGetValue(kitId, out var kit) ? kit.KitName : kitId.ToString("D")[..8]);

    /// <summary>Group match observations by person pair across services.
    /// Same-person observations (a person's kits matching each other) are
    /// excluded from groups and returned as warnings instead.</summary>
    public (IReadOnlyList<PersonMatchGroup> Groups, IReadOnlyList<string> Warnings)
        GroupMatchesByPerson(DnaObservationSet observations)
    {
        var warnings = new List<string>();
        var byPair = new Dictionary<(string, string), List<MatchObservation>>();
        foreach (var match in observations.Matches)
        {
            var keyA = PersonKeyOfKit(match.KitAId);
            var keyB = PersonKeyOfKit(match.KitBId);
            if (keyA == keyB)
            {
                warnings.Add(match.SharedCentimorgans >= DuplicateOrIdenticalTwinCm
                    ? $"{LabelOfKit(match.KitAId)}: kits match at {match.SharedCentimorgans:0} cM — " +
                      "duplicate kit or identical twins; verify these are one person, not twins."
                    : $"{LabelOfKit(match.KitAId)}: own kits match at {match.SharedCentimorgans:0} cM, " +
                      "below duplicate/twin range — link may be wrong.");
                continue;
            }
            var pair = string.CompareOrdinal(keyA, keyB) < 0 ? (keyA, keyB) : (keyB, keyA);
            if (!byPair.TryGetValue(pair, out var list)) byPair[pair] = list = [];
            list.Add(match);
        }

        var groups = byPair.Select(kv =>
        {
            var obs = kv.Value.OrderByDescending(o => o.SharedCentimorgans).ToList();
            // Representative: primary-kit observation if any, else highest cM.
            var representative = obs.FirstOrDefault(o =>
                    IsPrimaryKit(o.KitAId) && IsPrimaryKit(o.KitBId))
                ?? obs[0];
            return new PersonMatchGroup(kv.Key.Item1, kv.Key.Item2,
                LabelOfKey(kv.Key.Item1, obs), LabelOfKey(kv.Key.Item2, obs),
                obs, representative);
        }).OrderByDescending(g => g.BestCentimorgans).ToList();
        return (groups, warnings);
    }

    /// <summary>
    /// Collapse observations to person level for the tree builder: each
    /// linked person becomes one node keyed by their primary kit GUID,
    /// matches between a person's own kits drop out, and cross-service
    /// duplicates between two people keep the representative observation.
    /// Unlinked kits pass through unchanged (GUID-keyed, never name-merged).
    /// </summary>
    public DnaObservationSet PersonLevelObservations(DnaObservationSet observations)
    {
        Guid RepresentativeKit(Guid kitId) =>
            PersonOfKit(kitId)?.PrimaryKit?.KitId ?? kitId;

        var kits = new Dictionary<Guid, KitObservation>();
        foreach (var kit in observations.Kits)
        {
            RegisterKit(kit);
            var rep = RepresentativeKit(kit.KitId);
            if (rep == kit.KitId)
                kits.TryAdd(rep, kit with { KitName = LabelOfKit(kit.KitId) });
        }
        // Primary kit might not itself appear in this observation set.
        foreach (var group in _people.Values)
            if (group.PrimaryKit is { } primary && group.Kits.Any(k =>
                    observations.Kits.Any(o => o.KitId == k.KitId)))
                kits.TryAdd(primary.KitId, new KitObservation(primary.KitId,
                    group.DisplayName, primary.Service,
                    IsHomeKit: group.Kits.Any(k =>
                        observations.Kit(k.KitId)?.IsHomeKit == true)));

        var (groups, _) = GroupMatchesByPerson(observations);
        var matches = groups.Select(g =>
        {
            var rep = g.Representative;
            return rep with
            {
                KitAId = RepresentativeKit(rep.KitAId),
                KitBId = RepresentativeKit(rep.KitBId),
            };
        }).Where(m => m.KitAId != m.KitBId).ToList();

        var shared = observations.SharedMatches
            .Select(s => s with
            {
                KitAId = RepresentativeKit(s.KitAId),
                KitBId = RepresentativeKit(s.KitBId),
            })
            .Where(s => s.KitAId != s.KitBId)
            .DistinctBy(s => (s.KitAId, s.KitBId))
            .ToList();

        return new DnaObservationSet(kits.Values.ToList(), matches, shared);
    }

    private bool IsPrimaryKit(Guid kitId) =>
        PersonOfKit(kitId)?.PrimaryKit?.KitId == kitId;

    private string LabelOfKey(string key, List<MatchObservation> obs)
    {
        var kitId = obs.SelectMany(o => new[] { o.KitAId, o.KitBId })
            .First(id => PersonKeyOfKit(id) == key);
        return LabelOfKit(kitId);
    }

    private Dictionary<Guid, MatchObservation> CounterpartMatches(
        Guid kitId, DnaObservationSet observations)
    {
        var result = new Dictionary<Guid, MatchObservation>();
        foreach (var match in observations.Matches.Where(m => m.Involves(kitId)))
        {
            var other = match.Other(kitId);
            if (!result.TryGetValue(other, out var existing)
                || match.SharedCentimorgans > existing.SharedCentimorgans)
                result[other] = match;
        }
        return result;
    }

    private PersonKitGroup Attach(PersonKitGroup group, Guid kitId,
        KitLinkBasis basis, string note, IEnumerable<string>? warnings = null)
    {
        var kit = RequireKit(kitId);
        if (PersonOfKit(kitId) is { } existing)
        {
            if (existing.PersonId == group.PersonId) return group;
            throw new InvalidOperationException(
                $"Kit {kitId:D} already belongs to '{existing.DisplayName}'; " +
                "moving a kit between people is a reviewed edit, not a silent merge.");
        }
        group.Kits.Add(new PersonKit(kit.KitId, kit.KitName, kit.Service,
            IsPrimary: group.Kits.Count == 0, basis, note));
        _personOfKit[kitId] = group.PersonId;
        if (warnings is not null) group.Warnings.AddRange(warnings);
        return group;
    }

    private KitObservation RequireKit(Guid kitId) =>
        _kits.TryGetValue(kitId, out var kit) ? kit
        : throw new ArgumentException(
            $"Kit {kitId:D} is not registered; register the kit observation first.", nameof(kitId));
}
