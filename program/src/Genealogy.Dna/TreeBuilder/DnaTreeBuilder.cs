namespace Genealogy.Dna.TreeBuilder;

using Genealogy.Dna.MultiKit;

public sealed record TreeBuilderOptions(
    double ClusterMinimumCentimorgans = 20,
    double PossibleOnlyBelowCentimorgans = 20);

/// <summary>
/// Blind DNA-to-tree engine. Input is observations only — no existing tree,
/// no pre-known placements, kit names/GUIDs only. Output is proposals:
/// clusters, MRCA-couple hypotheses, connector paths, evidence, confidence.
/// Nothing is accepted here; see ProposalReview.
/// </summary>
public sealed class DnaTreeBuilder(TreeBuilderOptions? options = null)
{
    private readonly TreeBuilderOptions _options = options ?? new TreeBuilderOptions();

    /// <summary>Person-level build: multi-kit people collapse to one node
    /// (primary kit GUID) before clustering/placement, so a person tested
    /// on Ancestry + MyHeritage + GEDmatch gets ONE placement, not three.
    /// Cross-service observations are grouped, GUIDs retained in the
    /// registry. Unlinked kits stay GUID-keyed singletons.</summary>
    public TreeBuildResult Build(Guid homeKitId, DnaObservationSet observations,
        MultiKitRegistry multiKit)
    {
        ArgumentNullException.ThrowIfNull(multiKit);
        multiKit.RegisterKits(observations.Kits);
        var personLevel = multiKit.PersonLevelObservations(observations);
        var homeRep = multiKit.PersonOfKit(homeKitId)?.PrimaryKit?.KitId ?? homeKitId;
        return Build(homeRep, personLevel);
    }

    public TreeBuildResult Build(Guid homeKitId, DnaObservationSet observations)
    {
        var clusters = Cluster(homeKitId, observations);
        var clusterOf = clusters
            .SelectMany(c => c.MemberKitIds.Select(k => (Kit: k, c.ClusterId)))
            .ToDictionary(x => x.Kit, x => x.ClusterId);

        var people = new Dictionary<string, ProposedPerson>(StringComparer.Ordinal);
        var edges = new Dictionary<string, ProposedEdge>(StringComparer.Ordinal);
        string HomeNode() => AddPerson(people, $"kit:{homeKitId:D}", observations.NameOf(homeKitId),
            ProposedNodeRole.HomeKit, homeKitId);
        HomeNode();

        // One hypothetical MRCA couple per cluster that has a home match,
        // plus a shared home-side connector chain per cluster (depth set by
        // the strongest placement in it). Hypothesis, labelled unknown.
        var placements = new List<PlacementProposal>();
        var homeMatches = observations.Kits
            .Where(k => k.KitId != homeKitId)
            .Select(k => (Kit: k, Match: observations.BestMatch(homeKitId, k.KitId)))
            .Where(x => x.Match is not null)
            .OrderByDescending(x => x.Match!.SharedCentimorgans)
            .ToList();

        var clusterDepth = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (kit, match) in homeMatches)
        {
            var best = RelationshipRanges.CandidatesFor(match!.SharedCentimorgans).FirstOrDefault();
            if (best.Candidate is null) continue;
            var cid = clusterOf.GetValueOrDefault(kit.KitId, $"solo:{kit.KitId:D}");
            var depth = Math.Min(best.Candidate.GenerationsFromA, best.Candidate.GenerationsFromB);
            clusterDepth[cid] = Math.Max(clusterDepth.GetValueOrDefault(cid), depth);
        }

        foreach (var (kit, match) in homeMatches)
        {
            var m = match!;
            var candidates = RelationshipRanges.CandidatesFor(m.SharedCentimorgans);
            var best = candidates.FirstOrDefault().Candidate;
            var cid = clusterOf.GetValueOrDefault(kit.KitId, $"solo:{kit.KitId:D}");
            var cluster = clusters.FirstOrDefault(c => c.ClusterId == cid);
            var shared = observations.SharedMatchKits(homeKitId, kit.KitId);

            var matchNode = AddPerson(people, $"kit:{kit.KitId:D}", kit.KitName,
                ProposedNodeRole.MatchKit, kit.KitId, cid);

            string? mrcaA = null, mrcaB = null;
            var matchPath = new List<string> { matchNode };
            var homePath = new List<string> { HomeNode() };
            if (best is not null && best.GenerationsFromA > 0)
            {
                mrcaA = AddPerson(people, $"mrca:{cid}:a",
                    $"Unknown MRCA partner A (cluster {Short(cid)})", ProposedNodeRole.MrcaPartner, null, cid);
                mrcaB = AddPerson(people, $"mrca:{cid}:b",
                    $"Unknown MRCA partner B (cluster {Short(cid)})", ProposedNodeRole.MrcaPartner, null, cid);
                AddEdge(edges, mrcaA, mrcaB, ProposedEdgeKind.Spouse, null);

                // Direction of a removed relationship is unknowable blind:
                // use the deeper side for the match, flag it in evidence.
                var matchGens = Math.Max(best.GenerationsFromA, best.GenerationsFromB);
                var homeGens = clusterDepth.GetValueOrDefault(cid,
                    Math.Min(best.GenerationsFromA, best.GenerationsFromB));
                matchPath = Chain(people, edges, matchNode, mrcaA, matchGens,
                    $"conn:{kit.KitId:D}", cid, kit.KitName);
                homePath = Chain(people, edges, HomeNode(), mrcaA, homeGens,
                    $"conn:home:{cid}", cid, observations.NameOf(homeKitId));
            }

            var evidence = new List<EvidenceItem>
            {
                new("cM", $"{m.SharedCentimorgans:0.#} cM / {m.SegmentCount} segments to home kit ({m.Service})",
                    kit.KitId, m.SharedCentimorgans),
            };
            if (best is not null)
                evidence.Add(new("relationship-range",
                    $"Best cM fit: {best.Name} (range {best.MinCentimorgans:0}-{best.MaxCentimorgans:0} cM, avg {best.AverageCentimorgans:0})" +
                    (best.GenerationsFromA != best.GenerationsFromB
                        ? "; removed direction unknown blind" : ""), kit.KitId, m.SharedCentimorgans));
            evidence.Add(new("shared-matches",
                shared.Count == 0 ? "No shared matches observed"
                    : $"{shared.Count} shared match(es): {string.Join(", ", shared.Take(5).Select(observations.NameOf))}",
                kit.KitId));
            if (cluster is not null)
                evidence.Add(new("cluster",
                    $"Cluster {Short(cid)}: {cluster.MemberKitIds.Count} kits, density {cluster.Density:0.00}"));
            if (m.LongestSegmentCentimorgans is { } longest)
                evidence.Add(new("longest-segment", $"Longest segment {longest:0.#} cM", kit.KitId, longest));

            var confidence = Confidence(m, candidates.FirstOrDefault().Fit, shared.Count, cluster);
            var tier = Tier(m.SharedCentimorgans, shared.Count, confidence);
            var placement = new PlacementProposal
            {
                PlacementId = $"placement:{kit.KitId:D}",
                HomeKitId = homeKitId,
                MatchKitId = kit.KitId,
                MatchKitName = kit.KitName,
                SharedCentimorgans = m.SharedCentimorgans,
                SegmentCount = m.SegmentCount,
                ClusterId = cid,
                Candidates = candidates,
                MatchSidePathNodeIds = matchPath,
                HomeSidePathNodeIds = homePath,
                MrcaCoupleNodeIdA = mrcaA,
                MrcaCoupleNodeIdB = mrcaB,
                Evidence = evidence,
                Confidence = confidence,
                Tier = tier,
                State = tier == ConfidenceTier.PossibleOnly
                    ? ProposalState.PossibleOnly : ProposalState.Placed,
            };
            placement.History.Add($"Engine placed ({tier}, confidence {confidence:0.00}); not accepted until reviewed.");
            placements.Add(placement);
        }

        // Stamp MRCA couple ids back onto clusters.
        var finalClusters = clusters.Select(c =>
        {
            var p = placements.FirstOrDefault(x => x.ClusterId == c.ClusterId && x.MrcaCoupleNodeIdA is not null);
            return p is null ? c : c with { MrcaCoupleNodeIdA = p.MrcaCoupleNodeIdA, MrcaCoupleNodeIdB = p.MrcaCoupleNodeIdB };
        }).ToList();

        return new TreeBuildResult(homeKitId, finalClusters, placements,
            people.Values.ToList(), edges.Values.ToList());
    }

    /// <summary>Connected components over match + shared-match edges at or
    /// above the cM threshold. The home kit is EXCLUDED as a node: it matches
    /// every branch, so including it would merge unrelated branches into one
    /// cluster/MRCA. ContainsHomeKit means members match home. Singletons kept.</summary>
    public IReadOnlyList<DnaCluster> Cluster(Guid homeKitId, DnaObservationSet observations)
    {
        var adjacency = observations.Kits.Where(k => k.KitId != homeKitId)
            .ToDictionary(k => k.KitId, _ => new HashSet<Guid>());
        var edgePairs = new HashSet<(Guid, Guid)>();
        void Link(Guid a, Guid b)
        {
            if (a == b || !adjacency.ContainsKey(a) || !adjacency.ContainsKey(b)) return;
            adjacency[a].Add(b); adjacency[b].Add(a);
            edgePairs.Add(a.CompareTo(b) < 0 ? (a, b) : (b, a));
        }
        foreach (var m in observations.Matches)
            if (m.SharedCentimorgans >= _options.ClusterMinimumCentimorgans) Link(m.KitAId, m.KitBId);
        foreach (var s in observations.SharedMatches)
            if ((s.SharedCentimorgans ?? _options.ClusterMinimumCentimorgans) >= _options.ClusterMinimumCentimorgans)
                Link(s.KitAId, s.KitBId);

        var seen = new HashSet<Guid>();
        var clusters = new List<DnaCluster>();
        foreach (var kit in observations.Kits.Where(k => k.KitId != homeKitId)
                     .OrderBy(k => k.KitId.ToString("D"), StringComparer.Ordinal))
        {
            if (!seen.Add(kit.KitId)) continue;
            var members = new List<Guid>();
            var queue = new Queue<Guid>([kit.KitId]);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                members.Add(cur);
                foreach (var next in adjacency[cur].OrderBy(g => g.ToString("D"), StringComparer.Ordinal))
                    if (seen.Add(next)) queue.Enqueue(next);
            }
            members.Sort((x, y) => string.CompareOrdinal(x.ToString("D"), y.ToString("D")));
            var memberSet = members.ToHashSet();
            var internalEdges = edgePairs.Count(e => memberSet.Contains(e.Item1) && memberSet.Contains(e.Item2));
            clusters.Add(new DnaCluster(
                $"cluster:{members[0]:D}", members, internalEdges,
                members.Any(m => observations.BestMatch(homeKitId, m) is not null), null, null));
        }
        return clusters.OrderByDescending(c => c.ContainsHomeKit)
            .ThenByDescending(c => c.MemberKitIds.Count).ToList();
    }

    // Confidence: 0.45 cM-range fit + 0.25 shared-match support (saturates
    // at 5) + 0.20 cluster cohesion + 0.10 segment count (saturates at 10).
    // A ranking score for review order, never a proof probability.
    private static double Confidence(MatchObservation m, double fit, int sharedCount, DnaCluster? cluster) =>
        Math.Clamp(0.45 * fit
            + 0.25 * Math.Min(1, sharedCount / 5.0)
            + 0.20 * (cluster?.Density ?? 0)
            + 0.10 * Math.Min(1, m.SegmentCount / 10.0), 0, 1);

    private ConfidenceTier Tier(double cm, int sharedCount, double confidence)
    {
        // General possible-only rule: low cM with no shared-match support,
        // or very low overall confidence. No person is hardcoded.
        if ((cm < _options.PossibleOnlyBelowCentimorgans && sharedCount == 0) || confidence < 0.20)
            return ConfidenceTier.PossibleOnly;
        return confidence switch
        {
            >= 0.70 => ConfidenceTier.Strong,
            >= 0.45 => ConfidenceTier.Supported,
            _ => ConfidenceTier.Plausible,
        };
    }

    private static string Short(string clusterId) =>
        clusterId.Length > 16 ? clusterId[..16] + "…" : clusterId;

    private static string AddPerson(Dictionary<string, ProposedPerson> people, string nodeId,
        string label, ProposedNodeRole role, Guid? kitId = null, string? clusterId = null)
    {
        people.TryAdd(nodeId, new ProposedPerson(nodeId, label, role, kitId, clusterId));
        return nodeId;
    }

    private static void AddEdge(Dictionary<string, ProposedEdge> edges, string from, string to,
        ProposedEdgeKind kind, string? placementId)
    {
        var id = $"edge:{kind}:{from}->{to}";
        edges.TryAdd(id, new ProposedEdge(id, from, to, kind, placementId));
    }

    /// <summary>Connector chain child -> ... -> MRCA partner A. gens = steps
    /// up to the MRCA; intermediate nodes are unknown connectors.</summary>
    private static List<string> Chain(Dictionary<string, ProposedPerson> people,
        Dictionary<string, ProposedEdge> edges, string childNode, string mrcaNode,
        int gens, string prefix, string clusterId, string childLabel)
    {
        var path = new List<string> { childNode };
        var current = childNode;
        for (var step = 1; step < gens; step++)
        {
            var conn = AddPerson(people, $"{prefix}:{step}",
                $"Unknown connector (parent of {childLabel} line, gen {step})",
                ProposedNodeRole.Connector, null, clusterId);
            AddEdge(edges, conn, current, ProposedEdgeKind.ParentChild, null);
            path.Add(conn);
            current = conn;
        }
        AddEdge(edges, mrcaNode, current, ProposedEdgeKind.ParentChild, null);
        path.Add(mrcaNode);
        return path;
    }
}
