// Blank-DNA-base-first workflow (project author, 2026-12-28): start with a
// blank DNA database/project, import DNA kits/matches first, THEN import
// a GEDCOM tree. The cheat/key: GEDCOM DNA Markers GUID facts already on
// tree persons auto-link exact GUID to DNA-base kits. Never name-only.
// Unmatched and duplicate GUIDs are reported, never guessed/merged.
using Genealogy.Dna.TreeBuilder;

namespace Genealogy.Graph.Importers;

public enum DnaBaseStage { Blank, DnaImported, TreeImported, Reconciled }

public sealed record KitTreeLink(
    Guid KitId, string KitName, string TreeXref, string TreePersonName,
    string Basis); // "DNA-Markers-GUID" (auto) or "Confirmed" (manual)

public sealed record DnaBaseReconcileReport(
    IReadOnlyList<KitTreeLink> AutoLinked,
    IReadOnlyList<KitTreeLink> ConfirmedLinked,
    IReadOnlyList<Guid> UnmatchedKitGuids,
    IReadOnlyList<Guid> UnmatchedTreeMarkerGuids,
    IReadOnlyList<Guid> DuplicateTreeMarkerGuids,
    IReadOnlyList<string> PlacementReconciliations,
    IReadOnlyList<string> Notes);

/// <summary>
/// A project that starts as a blank DNA base. Order is enforced by stage:
/// DNA first, GEDCOM second, reconcile third. Tree-first loading remains
/// available via RealTreeLoader; this class is the DNA-first path.
/// </summary>
public sealed class DnaBaseProject
{
    private readonly Dictionary<Guid, KitObservation> _kits = [];
    private readonly List<MatchObservation> _matches = [];
    private readonly List<SharedMatchObservation> _shared = [];
    private readonly Dictionary<Guid, KitTreeLink> _links = [];

    public DnaBaseProject(string name) => Name = name;

    public string Name { get; }
    public DnaBaseStage Stage { get; private set; } = DnaBaseStage.Blank;
    public RealTreeLoadResult? Tree { get; private set; }
    public IReadOnlyCollection<KitObservation> Kits => _kits.Values;
    public IReadOnlyList<MatchObservation> Matches => _matches;
    public IReadOnlyCollection<KitTreeLink> Links => _links.Values;
    public List<string> History { get; } = ["Created blank DNA base (no tree, no kits)."];

    public DnaObservationSet Observations => new(
        _kits.Values.ToList(), _matches.ToList(), _shared.ToList());

    /// <summary>Step 1 (after blank): import DNA kits/matches. Repeatable;
    /// GUID-keyed, same name/different GUID never merged.</summary>
    public void ImportDna(DnaObservationSet observations, string source)
    {
        if (Stage == DnaBaseStage.TreeImported || Stage == DnaBaseStage.Reconciled)
            History.Add($"DNA import after tree import ({source}); re-reconcile required.");
        foreach (var kit in observations.Kits) _kits.TryAdd(kit.KitId, kit);
        _matches.AddRange(observations.Matches);
        _shared.AddRange(observations.SharedMatches);
        if (Stage == DnaBaseStage.Blank) Stage = DnaBaseStage.DnaImported;
        History.Add($"Imported DNA from {source}: {_kits.Count} kits, {_matches.Count} match observations.");
    }

    /// <summary>Step 2: import the GEDCOM tree into the DNA base.</summary>
    public void ImportTree(RealTreeLoadResult tree)
    {
        Tree = tree;
        Stage = DnaBaseStage.TreeImported;
        History.Add($"Imported GEDCOM tree '{tree.SourceName}': {tree.People.Count} people, " +
                    $"{tree.DnaMarkerCount} DNA Markers GUIDs.");
    }

    public void ImportTreeFile(string path, RealTreeOptions? options = null,
        bool isSample = false) =>
        ImportTree(RealTreeLoader.LoadFileStreaming(path, options, isSample));

    /// <summary>
    /// Step 3: reconcile. Auto-link ONLY exact DNA Markers GUID on a tree
    /// person == kit GUID in the DNA base. A GUID on 2+ tree persons is a
    /// duplicate: reported, NOT linked. Name similarity never links.
    /// Placement proposals for linked match kits are reconciled to the
    /// tree person (proposal state unchanged — placed != accepted).
    /// </summary>
    public DnaBaseReconcileReport Reconcile(
        IEnumerable<PlacementProposal>? placements = null)
    {
        if (Tree is null)
            throw new InvalidOperationException(
                "No GEDCOM tree imported yet — blank DNA base order is DNA first, GEDCOM second, reconcile third.");

        var markerOwners = new Dictionary<Guid, List<RealTreePerson>>();
        foreach (var person in Tree.People)
            foreach (var guid in person.DnaMarkerGuids)
            {
                if (!markerOwners.TryGetValue(guid, out var list))
                    markerOwners[guid] = list = [];
                if (!list.Contains(person)) list.Add(person);
            }

        var duplicates = markerOwners
            .Where(kv => kv.Value.Count > 1).Select(kv => kv.Key).ToList();
        var autoLinked = new List<KitTreeLink>();
        foreach (var (guid, owners) in markerOwners)
        {
            if (owners.Count != 1) continue; // duplicate: report, never link
            if (!_kits.TryGetValue(guid, out var kit)) continue;
            var link = new KitTreeLink(guid, kit.KitName,
                owners[0].XrefId, owners[0].Name, "DNA-Markers-GUID");
            _links[guid] = link;
            autoLinked.Add(link);
        }

        var confirmed = _links.Values
            .Where(l => l.Basis == "Confirmed").ToList();
        var unmatchedKits = _kits.Keys
            .Where(g => !_links.ContainsKey(g)).OrderBy(g => g).ToList();
        var unmatchedMarkers = markerOwners.Keys
            .Where(g => !_kits.ContainsKey(g) && !duplicates.Contains(g))
            .OrderBy(g => g).ToList();

        var placementNotes = new List<string>();
        foreach (var placement in placements ?? [])
        {
            if (_links.TryGetValue(placement.MatchKitId, out var link))
                placementNotes.Add(
                    $"Placement '{placement.MatchKitName}' reconciled to tree person " +
                    $"{link.TreePersonName} ({link.TreeXref}) via {link.Basis}; " +
                    $"proposal state stays {placement.State} (placed != accepted).");
            else
                placementNotes.Add(
                    $"Placement '{placement.MatchKitName}' has no GUID link to the tree; " +
                    "left unreconciled — confirm manually, never by name.");
        }

        Stage = DnaBaseStage.Reconciled;
        History.Add($"Reconciled: {autoLinked.Count} auto-linked by DNA Markers GUID, " +
                    $"{unmatchedKits.Count} kits unmatched, {duplicates.Count} duplicate marker GUIDs.");
        return new DnaBaseReconcileReport(autoLinked, confirmed, unmatchedKits,
            unmatchedMarkers, duplicates, placementNotes,
            ["Auto-link basis is exact DNA Markers GUID only; name-only linking is never performed."]);
    }

    /// <summary>Manual link after project author confirms identity. The only
    /// non-GUID path; requires an explicit confirmation note.</summary>
    public KitTreeLink ConfirmLink(Guid kitId, string treeXref, string confirmationNote)
    {
        if (Tree is null)
            throw new InvalidOperationException("Import the GEDCOM tree before confirming links.");
        if (string.IsNullOrWhiteSpace(confirmationNote))
            throw new ArgumentException(
                "Manual kit-to-tree linking requires a confirmation note; never link by name alone.",
                nameof(confirmationNote));
        if (!_kits.TryGetValue(kitId, out var kit))
            throw new ArgumentException($"Kit {kitId} is not in the DNA base.", nameof(kitId));
        var person = Tree.People.FirstOrDefault(p => p.XrefId == treeXref)
            ?? throw new ArgumentException($"Tree person {treeXref} not found.", nameof(treeXref));
        var link = new KitTreeLink(kitId, kit.KitName, treeXref, person.Name, "Confirmed");
        _links[kitId] = link;
        History.Add($"Confirmed link {kit.KitName} -> {person.Name} ({treeXref}): {confirmationNote}");
        return link;
    }
}
