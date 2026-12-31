// Kit management + auto-review (project author, 2026-12-28: "kit management to
// allow items like auto review of kits etc").
//
// Every tested kit is registered once (GUID-keyed, never name-merged),
// linked to its owner/person, with service, control level, primary flag,
// status, last import/review dates and a full audit history.
//
// Auto-review scans imports/placements/profile completeness and queues
// PROPOSALS ONLY: new matches, cM changes, unplaced/blue, orange abnormal
// cM, missing DNA Markers/citation, duplicate/twin warnings, multi-kit
// link candidates. Nothing here edits Ancestry/MyHeritage/FTDNA/23andMe/
// GEDmatch or any external site — a human approves or holds each item,
// and approval records intent, it does not perform the external edit.
using Genealogy.Dna.MultiKit;
using Genealogy.Dna.TreeBuilder;

namespace Genealogy.Dna.KitManagement;

/// <summary>Who controls the kit. Controlled kits (the project author's, Eleanor's,
/// Ronald's, Sara's, William Johnson's in real use) may receive proposed
/// DNA Markers/citation work; match-only kits get notes/proposals only
/// until the owner permits more.</summary>
public enum KitControl { Controlled, MatchOnly }

public enum KitStatus { Active, NeedsReview, Held, Archived }

public enum ReviewRule
{
    NewMatch,
    CmChanged,
    UnplacedMatch,
    BlueUnplaced,
    OrangeAbnormalCm,
    MissingMarkers,
    MissingCitation,
    DuplicateOrIdenticalTwinWarning,
    MultiKitLinkCandidate,
}

public enum ReviewItemState { Pending, Approved, Held, Dismissed }

public enum ReviewSeverity { Info, Normal, High }

public sealed record AuditEntry(
    DateTimeOffset AtUtc, string Actor, string Action, string Detail, Guid? KitId = null);

/// <summary>One managed tested kit. Reconstructed virtual kits are managed
/// separately (MultiKitRegistry) and never appear here as tested.</summary>
public sealed class ManagedKit
{
    internal ManagedKit(KitObservation kit, KitControl control) =>
        (KitId, KitName, Service, Control) = (kit.KitId, kit.KitName, kit.Service, control);

    public Guid KitId { get; }
    public string KitName { get; internal set; }
    public DnaService Service { get; internal set; }
    public KitControl Control { get; internal set; }
    public KitStatus Status { get; internal set; } = KitStatus.Active;
    public Guid? OwnerPersonId { get; internal set; }
    public string? OwnerName { get; internal set; }
    public DateTimeOffset? LastImportUtc { get; internal set; }
    public DateTimeOffset? LastReviewUtc { get; internal set; }
    public List<AuditEntry> History { get; } = [];

    public string ServiceBadge => Service switch
    {
        DnaService.Ancestry => "Ancestry",
        DnaService.MyHeritage => "MyHeritage",
        DnaService.FamilyTreeDna => "FTDNA",
        DnaService.TwentyThreeAndMe => "23andMe",
        DnaService.Gedmatch => "GEDmatch",
        _ => "Unknown service",
    };

    /// <summary>Markers/citation work may be proposed only for controlled kits.</summary>
    public bool CanProposeMarkersCitation => Control == KitControl.Controlled;
}

/// <summary>Profile completeness for one match kit/person, supplied by the
/// caller (tree audit, picture sweep, ...). Picture status uses the project author's
/// colours: Black solid/placed, Blue unplaced, Orange abnormal cM.</summary>
public enum PictureStatus { Unknown, Black, Blue, Orange }

public sealed record KitProfileCompleteness(
    bool? HasDnaMarkers = null,
    bool? HasCitation = null,
    PictureStatus Picture = PictureStatus.Unknown,
    string? PlacedRelationship = null,
    double? ExpectedCmMin = null,
    double? ExpectedCmMax = null);

public sealed class ReviewItem
{
    internal ReviewItem(string id, ReviewRule rule, Guid kitId, Guid? matchKitId,
        string title, string detail, string proposedAction, ReviewSeverity severity,
        DateTimeOffset createdUtc) =>
        (Id, Rule, KitId, MatchKitId, Title, Detail, ProposedAction, Severity, CreatedUtc) =
        (id, rule, kitId, matchKitId, title, detail, proposedAction, severity, createdUtc);

    /// <summary>Deterministic fingerprint: re-running auto-review never
    /// duplicates an item, and approved/held items are not regenerated.</summary>
    public string Id { get; }
    public ReviewRule Rule { get; }
    /// <summary>The managed kit this item is reviewed under.</summary>
    public Guid KitId { get; }
    public Guid? MatchKitId { get; }
    public string Title { get; }
    public string Detail { get; }
    /// <summary>What approval would authorise a human/agent to do later.
    /// Approval itself edits nothing external.</summary>
    public string ProposedAction { get; }
    public ReviewSeverity Severity { get; }
    public ReviewItemState State { get; internal set; } = ReviewItemState.Pending;
    public DateTimeOffset CreatedUtc { get; }
    public List<AuditEntry> History { get; } = [];
}

public sealed record AutoReviewOptions(
    double NewMatchMinimumCm = 20,
    double CmChangeMinimumCm = 5,
    double CmChangeMinimumFraction = 0.10,
    IReadOnlySet<ReviewRule>? EnabledRules = null)
{
    public bool Enabled(ReviewRule rule) => EnabledRules is null || EnabledRules.Contains(rule);
}

public sealed record AutoReviewInput(
    DnaObservationSet Current,
    DnaObservationSet? Previous = null,
    IReadOnlyList<PlacementProposal>? Placements = null,
    IReadOnlyDictionary<Guid, KitProfileCompleteness>? Completeness = null);

/// <summary>Kit registry/list + auto-review queue + audit history.
/// Wraps <see cref="MultiKitRegistry"/> for owner/person linking and
/// primary-kit choice; management metadata lives here.</summary>
public sealed class KitManager
{
    private readonly Dictionary<Guid, ManagedKit> _kits = [];
    private readonly Dictionary<Guid, KitSupportManager> _managers = [];
    private readonly Dictionary<string, ReviewItem> _queue = new(StringComparer.Ordinal);
    private readonly Func<DateTimeOffset> _clock;

    public KitManager(MultiKitRegistry? multiKit = null, Func<DateTimeOffset>? clock = null)
    {
        MultiKit = multiKit ?? new MultiKitRegistry();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public MultiKitRegistry MultiKit { get; }
    public IReadOnlyCollection<ManagedKit> Kits => _kits.Values;
    public IReadOnlyCollection<KitSupportManager> Managers => _managers.Values;
    public IReadOnlyList<ReviewItem> Queue =>
        _queue.Values.OrderBy(i => i.State).ThenByDescending(i => i.Severity)
            .ThenBy(i => i.CreatedUtc).ToList();
    public IReadOnlyList<ReviewItem> PendingQueue =>
        Queue.Where(i => i.State == ReviewItemState.Pending).ToList();
    public List<AuditEntry> AuditHistory { get; } = [];

    public ManagedKit? Kit(Guid kitId) =>
        _kits.TryGetValue(kitId, out var kit) ? kit : null;

    public bool IsPrimary(Guid kitId) =>
        MultiKit.PersonOfKit(kitId)?.PrimaryKit?.KitId == kitId;

    /// <summary>Register a tested kit for management. GUID-keyed: registering
    /// the same GUID again updates nothing silently; same name + different
    /// GUID is a different kit, always.</summary>
    public ManagedKit RegisterKit(KitObservation kit, KitControl control,
        string actor = "system")
    {
        MultiKit.RegisterKit(kit);
        if (_kits.TryGetValue(kit.KitId, out var existing)) return existing;
        var managed = new ManagedKit(kit, control);
        _kits[kit.KitId] = managed;
        Audit(managed, actor, "registered",
            $"{kit.KitName} ({managed.ServiceBadge}, {control}) registered for kit management.");
        return managed;
    }

    public void RegisterKits(IEnumerable<KitObservation> kits, KitControl control,
        string actor = "system")
    {
        foreach (var kit in kits) RegisterKit(kit, control, actor);
    }

    /// <summary>Link kit to owner/person (explicit confirmation, per multi-kit
    /// rule) and mirror owner onto the managed record.</summary>
    public PersonKitGroup LinkOwner(Guid personId, Guid kitId, string note,
        string actor = "Project author")
    {
        var group = MultiKit.LinkKitExplicit(personId, kitId, note);
        if (Kit(kitId) is { } managed)
        {
            managed.OwnerPersonId = personId;
            managed.OwnerName = group.DisplayName;
            Audit(managed, actor, "owner-linked",
                $"Linked to {group.DisplayName}: {note}");
        }
        return group;
    }

    public PersonKitGroup CreateOwner(string displayName, Guid kitId, string note,
        string actor = "Project author")
    {
        var group = MultiKit.CreatePerson(displayName, kitId, note);
        if (Kit(kitId) is { } managed)
        {
            managed.OwnerPersonId = group.PersonId;
            managed.OwnerName = displayName;
            Audit(managed, actor, "owner-linked", $"Owner created: {displayName}. {note}");
        }
        return group;
    }

    /// <summary>Mirror owner/person links made directly on the multi-kit
    /// registry onto managed records.</summary>
    public void SyncOwnersFromRegistry()
    {
        foreach (var group in MultiKit.People)
            foreach (var kit in group.Kits)
                if (Kit(kit.KitId) is { } managed)
                {
                    managed.OwnerPersonId = group.PersonId;
                    managed.OwnerName = group.DisplayName;
                }
    }

    public void SetPrimaryKit(Guid personId, Guid kitId, string actor = "Project author")
    {
        MultiKit.SetPrimaryKit(personId, kitId);
        if (Kit(kitId) is { } managed)
            Audit(managed, actor, "primary-set",
                $"{managed.KitName} ({managed.ServiceBadge}) is now the primary kit.");
    }

    public void SetControl(Guid kitId, KitControl control, string actor = "Project author")
    {
        var managed = RequireKit(kitId);
        managed.Control = control;
        Audit(managed, actor, "control-changed", $"Control set to {control}.");
    }

    public void SetStatus(Guid kitId, KitStatus status, string actor = "Project author",
        string? note = null)
    {
        var managed = RequireKit(kitId);
        managed.Status = status;
        Audit(managed, actor, "status-changed",
            $"Status set to {status}." + (note is null ? "" : $" {note}"));
    }

    public void RecordImport(Guid kitId, string detail, string actor = "system")
    {
        var managed = RequireKit(kitId);
        managed.LastImportUtc = _clock();
        Audit(managed, actor, "import", detail);
    }

    public void RecordReview(Guid kitId, string detail, string actor = "Project author")
    {
        var managed = RequireKit(kitId);
        managed.LastReviewUtc = _clock();
        if (managed.Status == KitStatus.NeedsReview) managed.Status = KitStatus.Active;
        Audit(managed, actor, "reviewed", detail);
    }

    // ---- Manager (support) vs owner -------------------------------------
    // One manager may support kits for many people; one person may have
    // many kits. Manager != owner, never assumed.

    public KitSupportManager RegisterManager(string displayName,
        Guid? managerPersonId = null, Guid? managerId = null, string actor = "Project author")
    {
        var manager = new KitSupportManager(managerId ?? Guid.NewGuid(),
            displayName, managerPersonId);
        _managers[manager.ManagerId] = manager;
        var entry = new AuditEntry(_clock(), actor, "manager-registered",
            $"Manager '{displayName}' registered (supports kits; not thereby an owner).");
        manager.History.Add(entry);
        AuditHistory.Add(entry);
        return manager;
    }

    public KitSupportManager? Manager(Guid managerId) =>
        _managers.TryGetValue(managerId, out var m) ? m : null;

    /// <summary>Assign a manager to support a person (kitId null = all their
    /// kits) or one specific kit, at a permission. Does NOT change owner.</summary>
    public ManagerAssignment AssignSupport(Guid managerId, Guid personId,
        KitPermission permission, string grantedBy, string note, Guid? kitId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(note);
        var manager = Manager(managerId)
            ?? throw new ArgumentException($"Unknown manager {managerId:D}.", nameof(managerId));
        if (MultiKit.Person(personId) is null)
            throw new ArgumentException($"Unknown person {personId:D}.", nameof(personId));
        if (kitId is { } id)
        {
            var owner = MultiKit.PersonOfKit(id);
            if (owner is null || owner.PersonId != personId)
                throw new ArgumentException(
                    $"Kit {id:D} does not belong to person {personId:D}; " +
                    "manager assignment cannot reassign ownership.", nameof(kitId));
        }
        var assignment = new ManagerAssignment(managerId, personId, kitId,
            permission, grantedBy, note, _clock());
        manager.Assignments.RemoveAll(a => a.PersonId == personId && a.KitId == kitId);
        manager.Assignments.Add(assignment);
        var entry = new AuditEntry(_clock(), grantedBy, "support-assigned",
            $"{manager.DisplayName} supports {(kitId is null ? "all kits of" : $"kit {kitId:D} of")} " +
            $"{MultiKit.Person(personId)!.DisplayName} at {permission}. {note} " +
            "(Manager is not the owner.)", kitId);
        manager.History.Add(entry);
        AuditHistory.Add(entry);
        if (kitId is { } k && Kit(k) is { } managed) managed.History.Add(entry);
        return assignment;
    }

    /// <summary>Effective permission of a manager on a kit: kit-level
    /// assignment wins, else person-level, else null (no support).</summary>
    public KitPermission? EffectivePermission(Guid managerId, Guid kitId)
    {
        var manager = Manager(managerId);
        var owner = MultiKit.PersonOfKit(kitId);
        if (manager is null || owner is null) return null;
        return manager.Assignments.FirstOrDefault(a => a.KitId == kitId)?.Permission
            ?? manager.Assignments.FirstOrDefault(a =>
                a.KitId is null && a.PersonId == owner.PersonId)?.Permission;
    }

    public IReadOnlyList<Guid> PersonsSupportedBy(Guid managerId) =>
        Manager(managerId)?.Assignments.Select(a => a.PersonId).Distinct().ToList() ?? [];

    public IReadOnlyList<ManagedKit> KitsSupportedBy(Guid managerId) =>
        Kits.Where(k => EffectivePermission(managerId, k.KitId) is not null).ToList();

    public IReadOnlyList<KitSupportManager> ManagersOfKit(Guid kitId) =>
        Managers.Where(m => EffectivePermission(m.ManagerId, kitId) is not null).ToList();

    /// <summary>Markers/citation proposals require Controlled permission
    /// for THIS manager on THIS kit — being manager of other kits, or
    /// owner of a different kit, grants nothing.</summary>
    public bool CanProposeMarkersCitation(Guid managerId, Guid kitId) =>
        EffectivePermission(managerId, kitId) == KitPermission.Controlled;

    public bool CanProposeNotes(Guid managerId, Guid kitId) =>
        EffectivePermission(managerId, kitId) is KitPermission.Controlled or KitPermission.NotesOnly;

    /// <summary>
    /// Run auto-review rules and queue new proposal items. Idempotent:
    /// deterministic item ids, existing pending/approved/held items are
    /// never duplicated or reset. Returns only newly queued items.
    /// Proposals only — no external site is touched.
    /// </summary>
    public IReadOnlyList<ReviewItem> RunAutoReview(AutoReviewInput input,
        AutoReviewOptions? options = null, string actor = "auto-review")
    {
        options ??= new AutoReviewOptions();
        var created = new List<ReviewItem>();
        void QueueItem(string fingerprint, ReviewRule rule, Guid kitId, Guid? matchKitId,
            string title, string detail, string proposedAction,
            ReviewSeverity severity = ReviewSeverity.Normal)
        {
            if (!options.Enabled(rule) || _queue.ContainsKey(fingerprint)) return;
            var item = new ReviewItem(fingerprint, rule, kitId, matchKitId, title,
                detail, proposedAction, severity, _clock());
            item.History.Add(new AuditEntry(_clock(), actor, "queued",
                "Auto-review proposal queued. No external edit made.", kitId));
            _queue[fingerprint] = item;
            created.Add(item);
            if (Kit(kitId) is { } managed && managed.Status == KitStatus.Active)
                managed.Status = KitStatus.NeedsReview;
        }

        var current = input.Current;
        // Register any unseen kits as match-only until a human says controlled.
        foreach (var kit in current.Kits) RegisterKit(kit, KitControl.MatchOnly, actor);

        // New matches + cM changes vs previous import, per managed kit.
        if (input.Previous is { } previous)
        {
            foreach (var match in current.Matches)
            {
                var before = previous.BestMatch(match.KitAId, match.KitBId);
                foreach (var (kitId, matchKitId) in BothWays(match))
                {
                    if (before is null)
                    {
                        if (match.SharedCentimorgans >= options.NewMatchMinimumCm)
                            QueueItem($"new:{kitId:D}:{matchKitId:D}:{match.SharedCentimorgans:0.#}",
                                ReviewRule.NewMatch, kitId, matchKitId,
                                $"New match: {current.NameOf(matchKitId)}",
                                $"{match.SharedCentimorgans:0.#} cM / {match.SegmentCount} segments " +
                                $"({match.Service}) appeared since last import.",
                                "Review placement; propose MRCA/placement before any tree edit.");
                    }
                    else
                    {
                        var delta = match.SharedCentimorgans - before.SharedCentimorgans;
                        if (Math.Abs(delta) >= options.CmChangeMinimumCm
                            && Math.Abs(delta) >= options.CmChangeMinimumFraction
                                * Math.Max(before.SharedCentimorgans, 1))
                            QueueItem($"cmchange:{kitId:D}:{matchKitId:D}:" +
                                      $"{before.SharedCentimorgans:0.#}->{match.SharedCentimorgans:0.#}",
                                ReviewRule.CmChanged, kitId, matchKitId,
                                $"cM changed: {current.NameOf(matchKitId)}",
                                $"{before.SharedCentimorgans:0.#} cM -> {match.SharedCentimorgans:0.#} cM " +
                                $"({delta:+0.#;-0.#} cM). Placement/orange status may need recheck.",
                                "Recheck placed relationship range (orange rule) before changing any picture.",
                                ReviewSeverity.High);
                    }
                }
            }
        }

        // Placement-driven: unplaced / blue / orange.
        foreach (var placement in input.Placements ?? [])
        {
            var home = placement.HomeKitId;
            var matchKit = placement.MatchKitId;
            if (placement.State is ProposalState.PossibleOnly or ProposalState.NeedsReview)
                QueueItem($"unplaced:{home:D}:{matchKit:D}", ReviewRule.UnplacedMatch,
                    home, matchKit,
                    $"Unplaced match: {placement.MatchKitName}",
                    $"{placement.SharedCentimorgans:0.#} cM, tier {placement.Tier}, " +
                    $"state {placement.State}. Placed != accepted.",
                    "Review evidence; approve/hold placement. Blue picture until placed.");
            if (placement.Tier == ConfidenceTier.PossibleOnly)
                QueueItem($"blue:{home:D}:{matchKit:D}", ReviewRule.BlueUnplaced,
                    home, matchKit,
                    $"Blue unplaced: {placement.MatchKitName}",
                    "PossibleOnly tier — MRCA/service not proven. Blue = unplaced.",
                    "Keep blue; work shared matches for MRCA before placing.");
        }

        // Completeness-driven: orange, missing markers/citation, blue.
        foreach (var (kitId, profile) in input.Completeness ?? new Dictionary<Guid, KitProfileCompleteness>())
        {
            var managed = Kit(kitId);
            var name = current.NameOf(kitId);
            if (profile.Picture == PictureStatus.Orange)
                QueueItem($"orange:{kitId:D}", ReviewRule.OrangeAbnormalCm, kitId, null,
                    $"Orange abnormal cM: {name}",
                    $"Placed as {profile.PlacedRelationship ?? "unknown relationship"}; " +
                    "cM out of range for that placement (judged vs kit owner, via MRCA path).",
                    "Verify placement/path first; orange stays until placement or cM is explained.",
                    ReviewSeverity.High);
            if (profile.Picture == PictureStatus.Blue)
                QueueItem($"blue:{kitId:D}", ReviewRule.BlueUnplaced, kitId, null,
                    $"Blue unplaced: {name}",
                    "Blue picture — unplaced or placement not proven.",
                    "Find MRCA/placement; do not turn black on name alone.");
            if (profile.ExpectedCmMin is { } min && profile.ExpectedCmMax is { } max)
            {
                foreach (var match in current.Matches.Where(m => m.Involves(kitId)))
                {
                    if (match.SharedCentimorgans < min || match.SharedCentimorgans > max)
                        QueueItem($"orange-cm:{kitId:D}:{match.Other(kitId):D}:" +
                                  $"{match.SharedCentimorgans:0.#}",
                            ReviewRule.OrangeAbnormalCm, kitId, match.Other(kitId),
                            $"Orange check: {name}",
                            $"{match.SharedCentimorgans:0.#} cM vs placed range {min:0}-{max:0} cM " +
                            $"({profile.PlacedRelationship ?? "placed relationship"}).",
                            "Verify MRCA path and relationship to kit owner before marking orange.",
                            ReviewSeverity.High);
                }
            }
            if (profile.HasDnaMarkers == false)
                QueueItem($"markers:{kitId:D}", ReviewRule.MissingMarkers, kitId, null,
                    $"Missing DNA Markers: {name}",
                    "Built-in DNA Markers fact (GUID only) not present.",
                    managed?.CanProposeMarkersCitation == true
                        ? "Propose adding built-in DNA Markers GUID (controlled kit). External edit only after approval."
                        : "Match-only kit: note only / ask owner permission. Do not write markers.");
            if (profile.HasCitation == false)
                QueueItem($"citation:{kitId:D}", ReviewRule.MissingCitation, kitId, null,
                    $"Missing citation: {name}",
                    "AncestryDNA citation not present exactly once.",
                    managed?.CanProposeMarkersCitation == true
                        ? "Propose adding citation exactly once (controlled kit). External edit only after approval."
                        : "Match-only kit: note only / ask owner permission. Do not write citation.");
        }

        // Duplicate / identical-twin warnings + multi-kit link candidates.
        var (_, groupWarnings) = MultiKit.GroupMatchesByPerson(current);
        foreach (var warning in groupWarnings)
            QueueItem($"dupwarn:{warning.GetHashCode(StringComparison.Ordinal):x}",
                ReviewRule.DuplicateOrIdenticalTwinWarning,
                current.Kits.FirstOrDefault()?.KitId ?? Guid.Empty, null,
                "Duplicate / identical-twin warning", warning,
                "Confirm duplicate kit vs identical twins explicitly; never auto-link.",
                ReviewSeverity.High);

        var kits = current.Kits.ToList();
        for (var i = 0; i < kits.Count; i++)
        for (var j = i + 1; j < kits.Count; j++)
        {
            if (MultiKit.PersonOfKit(kits[i].KitId) is { } pa
                && MultiKit.PersonOfKit(kits[j].KitId) is { } pb
                && pa.PersonId == pb.PersonId) continue;
            var proposal = MultiKit.EvaluateCandidate(kits[i].KitId, kits[j].KitId, current);
            if (proposal.State == KitLinkState.EligibleToAutoLink)
                QueueItem($"linkcandidate:{kits[i].KitId:D}:{kits[j].KitId:D}",
                    ReviewRule.MultiKitLinkCandidate, kits[i].KitId, kits[j].KitId,
                    $"Multi-kit link candidate: {kits[i].KitName} + {kits[j].KitName}",
                    string.Join(" ", proposal.Evidence),
                    "Approve to link as one person (GUIDs retained), or hold. Name alone never links.");
            else if (proposal.Warnings.Any(w => w.Contains("identical twins", StringComparison.OrdinalIgnoreCase)))
                QueueItem($"twinwarn:{kits[i].KitId:D}:{kits[j].KitId:D}",
                    ReviewRule.DuplicateOrIdenticalTwinWarning, kits[i].KitId, kits[j].KitId,
                    $"Duplicate or identical twins: {kits[i].KitName} / {kits[j].KitName}",
                    string.Join(" ", proposal.Warnings),
                    "Explicit confirmation required: duplicate kit or identical twins are different answers.",
                    ReviewSeverity.High);
        }

        if (created.Count > 0)
            AuditHistory.Add(new AuditEntry(_clock(), actor, "auto-review",
                $"Queued {created.Count} proposal item(s). No external edits made."));
        return created;
    }

    /// <summary>Approve a proposal. Records intent + audit only; performing
    /// any external edit remains a separate, explicitly directed step.</summary>
    public ReviewItem Approve(string itemId, string actor = "Project author", string? note = null) =>
        Decide(itemId, ReviewItemState.Approved, actor, note);

    /// <summary>Hold a proposal: stays queued, auto-review will not
    /// regenerate or reset it.</summary>
    public ReviewItem Hold(string itemId, string actor = "Project author", string? note = null) =>
        Decide(itemId, ReviewItemState.Held, actor, note);

    public ReviewItem Dismiss(string itemId, string actor = "Project author", string? note = null) =>
        Decide(itemId, ReviewItemState.Dismissed, actor, note);

    /// <summary>Release a held item back to pending.</summary>
    public ReviewItem ReleaseHold(string itemId, string actor = "Project author", string? note = null)
    {
        var item = RequireItem(itemId);
        if (item.State != ReviewItemState.Held)
            throw new InvalidOperationException($"Item is {item.State}, not Held.");
        item.State = ReviewItemState.Pending;
        item.History.Add(new AuditEntry(_clock(), actor, "hold-released",
            note ?? "Released back to pending.", item.KitId));
        return item;
    }

    private ReviewItem Decide(string itemId, ReviewItemState state, string actor, string? note)
    {
        var item = RequireItem(itemId);
        item.State = state;
        var entry = new AuditEntry(_clock(), actor, state.ToString().ToLowerInvariant(),
            (note ?? item.ProposedAction) +
            " (Proposal only — no external site edited.)", item.KitId);
        item.History.Add(entry);
        AuditHistory.Add(entry);
        if (Kit(item.KitId) is { } managed)
        {
            managed.History.Add(entry);
            managed.LastReviewUtc = _clock();
        }
        return item;
    }

    private static IEnumerable<(Guid KitId, Guid MatchKitId)> BothWays(MatchObservation match)
    {
        yield return (match.KitAId, match.KitBId);
        yield return (match.KitBId, match.KitAId);
    }

    private void Audit(ManagedKit managed, string actor, string action, string detail)
    {
        var entry = new AuditEntry(_clock(), actor, action, detail, managed.KitId);
        managed.History.Add(entry);
        AuditHistory.Add(entry);
    }

    private ManagedKit RequireKit(Guid kitId) =>
        Kit(kitId) ?? throw new ArgumentException(
            $"Kit {kitId:D} is not registered for management.", nameof(kitId));

    private ReviewItem RequireItem(string itemId) =>
        _queue.TryGetValue(itemId, out var item) ? item
        : throw new ArgumentException($"Unknown review item '{itemId}'.", nameof(itemId));
}
