// Ancestry multi-kit import (2026-12-31): point at one match-list
// file per kit (CSV or TSV, user-supplied export only — no scraping,
// no unofficial API), preview the whole batch, confirm or cancel.
// Kits are GUID-keyed and NEVER merged by name: same display name +
// different GUID stays two kits (the three-Robert-Hammonds rule).
// Owner, manager and permission are per-kit dialog choices; manager
// is not owner. Re-import dedupes observations by kit-pair+service:
// unchanged rows count as unchanged, changed cM/segments update the
// dated observation, older files never overwrite newer observations.
// Confirmed observations feed the blind DNA-to-tree builder and
// persist in FrexStore (observations only, never raw DNA).
using System.Globalization;
using System.Text.RegularExpressions;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.TreeBuilder;

namespace Genealogy.Graph.Importers;

/// <summary>One kit's match-list file plus its dialog choices.</summary>
public sealed record AncestryKitFileInput(
    string FileName,
    string Content,
    Guid? HomeKitId = null,
    string? HomeKitName = null,
    Guid? OwnerPersonId = null,
    string? OwnerName = null,
    Guid? ManagerId = null,
    string? ManagerName = null,
    KitPermission Permission = KitPermission.ViewOnly,
    KitControl Control = KitControl.MatchOnly,
    bool MakePrimary = false,
    DateTimeOffset? ObservedUtc = null);

public sealed record AncestryFilePreview(
    string FileName, string Delimiter, Guid? HomeKitId, string? HomeKitName,
    int Rows, int Matches, int SharedMatches, int SkippedRows,
    IReadOnlyList<string> Warnings, IReadOnlyList<string> Errors);

public sealed record AncestryMultiKitPreview(
    string PreviewId,
    IReadOnlyList<AncestryFilePreview> Files,
    int Kits, int NewKits, int ExistingKits,
    int Matches, int NewMatches, int UpdatedMatches, int UnchangedMatches,
    int SharedMatches, int NewSharedMatches,
    IReadOnlyList<string> Warnings, IReadOnlyList<string> Errors,
    bool CanConfirm)
{
    /// <summary>Per-kit prompts when an accessor context is supplied:
    /// every accessible kit is offered, included or not.</summary>
    public IReadOnlyList<KitImportPrompt> Prompts { get; init; } = [];
    public Guid? AccessorPersonId { get; init; }
}

/// <summary>Import prompt for one accessible kit: import it in this
/// batch, skip it, or decide later. Shown per kit at preview.</summary>
public sealed record KitImportPrompt(
    Guid KitId, string KitName, string? OwnerName,
    KitPermission Access, bool IncludedInBatch,
    DateTimeOffset? LastImportUtc, string Reason);

public enum KitImportDecision { Import, Skip, Later }

public sealed record AncestryMultiKitResult(
    string PreviewId, int Files, int KitsRegistered, int KitsExisting,
    int MatchesNew, int MatchesUpdated, int MatchesUnchanged,
    int SharedMatchesNew, IReadOnlyList<Guid> HomeKitIds,
    IReadOnlyList<string> Notes);

/// <summary>Dated match observation with provenance (source file).</summary>
public sealed record AncestryMatchRecord(
    Guid KitAId, Guid KitBId, double SharedCentimorgans, int SegmentCount,
    double? LongestSegmentCentimorgans, string? EstimatedRelationship,
    string? Side, string SourceFile, DateTimeOffset ObservedUtc)
{
    public MatchObservation ToObservation() => new(
        KitAId, KitBId, SharedCentimorgans, SegmentCount,
        DnaService.Ancestry, LongestSegmentCentimorgans);
}

public sealed record AncestrySharedMatchRecord(
    Guid KitAId, Guid KitBId, string SourceFile, DateTimeOffset ObservedUtc);

public sealed record AncestryKitRecord(
    Guid KitId, string KitName, bool IsHomeKit,
    Guid? OwnerPersonId, string? OwnerName,
    Guid? ManagerId, string? ManagerName, string Permission, string Control);

public sealed record AncestryObservationSnapshot(
    IReadOnlyList<AncestryKitRecord> Kits,
    IReadOnlyList<AncestryMatchRecord> Matches,
    IReadOnlyList<AncestrySharedMatchRecord> SharedMatches);

/// <summary>
/// Dedupe store for Ancestry observations across kits and re-imports.
/// Key is the unordered kit GUID pair (+ service, fixed Ancestry here);
/// display names are never a key. Newer observation wins on change;
/// an older-dated file cannot overwrite a newer observation.
/// </summary>
public sealed class AncestryObservationStore
{
    private readonly Dictionary<Guid, KitObservation> _kits = [];
    private readonly Dictionary<(Guid, Guid), AncestryMatchRecord> _matches = [];
    private readonly Dictionary<(Guid, Guid), AncestrySharedMatchRecord> _shared = [];
    private readonly Dictionary<Guid, AncestryKitRecord> _kitMeta = [];

    public IReadOnlyCollection<KitObservation> Kits => _kits.Values;
    public IReadOnlyCollection<AncestryMatchRecord> Matches => _matches.Values;
    public IReadOnlyCollection<AncestrySharedMatchRecord> SharedMatches => _shared.Values;
    public AncestryKitRecord? KitMeta(Guid kitId) =>
        _kitMeta.TryGetValue(kitId, out var m) ? m : null;

    private static (Guid, Guid) Pair(Guid a, Guid b) =>
        a.CompareTo(b) < 0 ? (a, b) : (b, a);

    public (int New, int Updated, int Unchanged, int Stale) MergeMatches(
        IEnumerable<AncestryMatchRecord> records, bool dryRun = false)
    {
        int added = 0, updated = 0, unchanged = 0, stale = 0;
        // Dry-run must see intra-batch duplicates too: work on a copy.
        var target = dryRun
            ? new Dictionary<(Guid, Guid), AncestryMatchRecord>(_matches)
            : _matches;
        foreach (var record in records)
        {
            if (record.KitAId == record.KitBId) continue;
            var key = Pair(record.KitAId, record.KitBId);
            if (!target.TryGetValue(key, out var existing))
            { target[key] = record; added++; }
            else if (existing.SharedCentimorgans == record.SharedCentimorgans
                     && existing.SegmentCount == record.SegmentCount
                     && existing.LongestSegmentCentimorgans
                        == record.LongestSegmentCentimorgans)
                unchanged++;
            else if (record.ObservedUtc < existing.ObservedUtc)
                stale++;
            else
            { target[key] = record; updated++; }
        }
        return (added, updated, unchanged, stale);
    }

    public int MergeShared(
        IEnumerable<AncestrySharedMatchRecord> records, bool dryRun = false)
    {
        var target = dryRun
            ? new Dictionary<(Guid, Guid), AncestrySharedMatchRecord>(_shared)
            : _shared;
        var added = 0;
        foreach (var record in records)
        {
            if (record.KitAId == record.KitBId) continue;
            if (target.TryAdd(Pair(record.KitAId, record.KitBId), record)) added++;
        }
        return added;
    }

    /// <summary>Register a kit GUID. First name wins; a later file
    /// calling the same GUID something else warns, never renames.</summary>
    public string? RegisterKit(KitObservation kit, AncestryKitRecord? meta = null)
    {
        string? warning = null;
        if (_kits.TryGetValue(kit.KitId, out var existing))
        {
            if (!existing.KitName.Equals(kit.KitName, StringComparison.OrdinalIgnoreCase))
                warning = $"GUID {kit.KitId:D} already known as '{existing.KitName}'; " +
                          $"file name '{kit.KitName}' does not rename it.";
            if (kit.IsHomeKit && !existing.IsHomeKit)
                _kits[kit.KitId] = existing with { IsHomeKit = true };
        }
        else _kits[kit.KitId] = kit;
        if (meta is not null) _kitMeta[kit.KitId] = meta;
        return warning;
    }

    /// <summary>Blind-builder feed: kit names/GUIDs + observations only.</summary>
    public DnaObservationSet ToObservationSet() => new(
        _kits.Values.OrderBy(k => k.KitName, StringComparer.OrdinalIgnoreCase).ToList(),
        _matches.Values.Select(m => m.ToObservation()).ToList(),
        _shared.Values.Select(s =>
            new SharedMatchObservation(s.KitAId, s.KitBId)).ToList());

    public AncestryObservationSnapshot Snapshot() => new(
        _kits.Values.Select(k => _kitMeta.TryGetValue(k.KitId, out var m)
            ? m with { KitName = k.KitName, IsHomeKit = k.IsHomeKit }
            : new AncestryKitRecord(k.KitId, k.KitName, k.IsHomeKit,
                null, null, null, null,
                KitPermission.ViewOnly.ToString(), KitControl.MatchOnly.ToString()))
            .ToList(),
        _matches.Values.ToList(), _shared.Values.ToList());

    public void Restore(AncestryObservationSnapshot snapshot)
    {
        _kits.Clear(); _matches.Clear(); _shared.Clear(); _kitMeta.Clear();
        foreach (var k in snapshot.Kits)
        {
            _kits[k.KitId] = new KitObservation(
                k.KitId, k.KitName, DnaService.Ancestry, k.IsHomeKit);
            _kitMeta[k.KitId] = k;
        }
        foreach (var m in snapshot.Matches) _matches[Pair(m.KitAId, m.KitBId)] = m;
        foreach (var s in snapshot.SharedMatches) _shared[Pair(s.KitAId, s.KitBId)] = s;
    }
}

/// <summary>Batch preview/confirm/cancel over per-kit Ancestry files.</summary>
public sealed class AncestryMultiKitImportService
{
    private readonly KitManager _kits;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Dictionary<string, Staged> _staged = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public AncestryMultiKitImportService(
        KitManager kits, AncestryObservationStore? store = null,
        Func<DateTimeOffset>? clock = null)
    {
        _kits = kits;
        Store = store ?? new AncestryObservationStore();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public AncestryObservationStore Store { get; }

    /// <summary>Called after a confirmed import (persistence hook).</summary>
    public Action<AncestryObservationSnapshot>? OnConfirmed { get; set; }

    private sealed record ParsedFile(
        AncestryKitFileInput Input, AncestryFilePreview Preview,
        IReadOnlyList<KitObservation> Kits,
        IReadOnlyList<AncestryMatchRecord> Matches,
        IReadOnlyList<AncestrySharedMatchRecord> Shared);

    private sealed record Staged(
        AncestryMultiKitPreview Preview, IReadOnlyList<ParsedFile> Files);

    /// <summary>Manual-entry/access registry, when wired: import
    /// offers the accessor's accessible kits and prompts per kit.</summary>
    public ManualPersonEntryService? ManualEntry { get; set; }

    /// <summary>Accessible kits offered for import, with why: never
    /// imported, or last import date. View-only kits are offered as
    /// view-only — importing observations is read work, but the
    /// permission travels with the prompt so the choice is informed.</summary>
    public IReadOnlyList<KitImportPrompt> OfferAccessibleKits(
        Guid accessorPersonId, IReadOnlyCollection<Guid>? includedKitIds = null)
    {
        if (ManualEntry is null) return [];
        return ManualEntry.AccessibleKits(accessorPersonId)
            .Where(a => a.Service == DnaService.Ancestry)
            .Select(a => new KitImportPrompt(
                a.KitId, a.KitName, a.OwnerName, a.Access,
                includedKitIds?.Contains(a.KitId) == true,
                a.LastImportUtc,
                a.LastImportUtc is null
                    ? "Accessible kit never imported; point at its match-list file to include it."
                    : $"Accessible kit last imported {a.LastImportUtc:yyyy-MM-dd}; re-import dedupes."))
            .ToList();
    }

    /// <summary>Point at files on disk: one match-list file per kit.</summary>
    public AncestryMultiKitPreview PreviewFiles(
        IReadOnlyList<(string Path, AncestryKitFileInput Options)> files)
        => Preview(files.Select(f => f.Options with
        {
            FileName = Path.GetFileName(f.Path),
            Content = File.ReadAllText(f.Path),
        }).ToList());

    /// <summary>Parse + report only. Registry and store unchanged.</summary>
    public AncestryMultiKitPreview Preview(
        IReadOnlyList<AncestryKitFileInput> files,
        Guid? accessorPersonId = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
            throw new ArgumentException("Point at at least one kit file.", nameof(files));
        var parsed = files.Select(Parse).ToList();
        var warnings = parsed.SelectMany(p => p.Preview.Warnings
            .Select(w => $"{p.Preview.FileName}: {w}")).ToList();
        var errors = parsed.SelectMany(p => p.Preview.Errors
            .Select(e => $"{p.Preview.FileName}: {e}")).ToList();

        // Same home kit in two files: observations merge, but owner /
        // manager / permission choices must agree — never silently pick.
        foreach (var group in parsed
                     .Where(p => p.Preview.HomeKitId is not null)
                     .GroupBy(p => p.Preview.HomeKitId!.Value)
                     .Where(g => g.Count() > 1))
        {
            warnings.Add($"Home kit {group.Key:D} appears in {group.Count()} files; " +
                         "observations will merge by GUID pair.");
            var choices = group.Select(p => (
                p.Input.OwnerPersonId, p.Input.OwnerName?.ToLowerInvariant(),
                p.Input.ManagerId, p.Input.ManagerName?.ToLowerInvariant(),
                p.Input.Permission, p.Input.Control)).Distinct().Count();
            if (choices > 1)
                errors.Add($"Home kit {group.Key:D}: files disagree on " +
                           "owner/manager/permission; align the choices and re-preview.");
        }

        foreach (var p in parsed)
        {
            if (p.Input.OwnerPersonId is { } ownerId
                && _kits.MultiKit.Person(ownerId) is null)
                errors.Add($"{p.Preview.FileName}: owner person {ownerId:D} does not exist.");
            if (p.Input.ManagerId is { } managerId && _kits.Manager(managerId) is null)
                errors.Add($"{p.Preview.FileName}: manager {managerId:D} does not exist.");
            if (p.Preview.HomeKitId is { } home
                && _kits.MultiKit.PersonOfKit(home) is { } current)
            {
                if (p.Input.OwnerPersonId is { } wanted && wanted != current.PersonId)
                    errors.Add($"{p.Preview.FileName}: home kit already belongs to " +
                               $"'{current.DisplayName}'; import cannot reassign ownership.");
                else if (!string.IsNullOrWhiteSpace(p.Input.OwnerName)
                         && !p.Input.OwnerName.Equals(current.DisplayName,
                             StringComparison.OrdinalIgnoreCase))
                    errors.Add($"{p.Preview.FileName}: home kit already belongs to " +
                               $"'{current.DisplayName}'; a different owner name " +
                               "cannot take it over (name is not identity).");
            }
        }

        var allKits = parsed.SelectMany(p => p.Kits)
            .GroupBy(k => k.KitId).Select(g => g.First()).ToList();
        var existingKits = allKits.Count(k =>
            _kits.Kit(k.KitId) is not null
            || Store.Kits.Any(s => s.KitId == k.KitId));
        var allMatches = parsed.SelectMany(p => p.Matches).ToList();
        var allShared = parsed.SelectMany(p => p.Shared).ToList();
        var (newMatches, updated, unchanged, stale) =
            Store.MergeMatches(allMatches, dryRun: true);
        if (stale > 0)
            warnings.Add($"{stale} match observation(s) are older than the stored " +
                         "observation and will not overwrite it.");
        var includedHomes = parsed
            .Select(p => p.Preview.HomeKitId)
            .Where(id => id is not null).Select(id => id!.Value).ToHashSet();
        var prompts = accessorPersonId is { } accessor
            ? OfferAccessibleKits(accessor, includedHomes)
            : [];
        if (accessorPersonId is not null)
        {
            // Never auto-import others' kits: with an accessor
            // context, every home kit in the batch must be one the
            // accessor has a recorded access level for. Record the
            // access first, then the per-kit prompt governs import.
            var accessible = prompts.Select(p => p.KitId).ToHashSet();
            foreach (var home in includedHomes.Where(h => !accessible.Contains(h)))
                errors.Add($"Kit {home:D} is in the batch but the accessor " +
                           "has no access record for it; record access " +
                           "(controlled/notes/view) first — others' kits " +
                           "are never auto-imported.");
            foreach (var prompt in prompts.Where(p => !p.IncludedInBatch))
                warnings.Add($"Accessible kit '{prompt.KitName}' " +
                             $"({prompt.Access}) is not in this batch; " +
                             "add its file or decide Later at confirm.");
        }
        var preview = new AncestryMultiKitPreview(
            Guid.NewGuid().ToString("N"),
            parsed.Select(p => p.Preview).ToList(),
            allKits.Count, allKits.Count - existingKits, existingKits,
            allMatches.Count, newMatches, updated, unchanged,
            allShared.Count, Store.MergeShared(allShared, dryRun: true),
            warnings, errors, CanConfirm: errors.Count == 0)
        {
            Prompts = prompts,
            AccessorPersonId = accessorPersonId,
        };
        lock (_gate) _staged[preview.PreviewId] = new Staged(preview, parsed);
        return preview;
    }

    /// <summary>Apply a staged batch exactly once. When the preview
    /// carried an accessor context, a per-kit decision is required
    /// for every prompted kit: Import applies its file, Skip/Later
    /// holds it out of this batch. No kit imports unprompted.</summary>
    public AncestryMultiKitResult Confirm(
        string previewId,
        IReadOnlyDictionary<Guid, KitImportDecision>? decisions = null)
    {
        Staged staged;
        lock (_gate)
        {
            if (!_staged.TryGetValue(previewId, out staged!))
                throw new ArgumentException(
                    "Unknown or already-used import preview; preview the files again.",
                    nameof(previewId));
        }
        // Validate per-kit decisions BEFORE consuming the preview, so
        // a missing decision can be supplied and confirm retried.
        if (staged.Preview.AccessorPersonId is not null)
        {
            var undecided = staged.Preview.Prompts
                .Where(p => decisions?.ContainsKey(p.KitId) != true)
                .Select(p => p.KitName).ToList();
            if (undecided.Count > 0)
                throw new InvalidOperationException(
                    "Per-kit decision required before import for: " +
                    string.Join(", ", undecided) +
                    ". Choose Import, Skip or Later for each accessible kit.");
        }
        lock (_gate) _staged.Remove(previewId);
        if (!staged.Preview.CanConfirm)
            throw new InvalidOperationException(
                "Preview has errors and cannot be confirmed: " +
                string.Join(" ", staged.Preview.Errors));
        var notes = new List<string>(staged.Preview.Warnings);
        int registered = 0, existing = 0;
        var homeKitIds = new List<Guid>();
        var filesToApply = staged.Files;
        if (staged.Preview.AccessorPersonId is not null)
        {
            var held = decisions!
                .Where(kv => kv.Value != KitImportDecision.Import)
                .Select(kv => kv.Key).ToHashSet();
            foreach (var kitId in held)
                notes.Add($"Kit {kitId:D} held out of this import " +
                          $"({decisions![kitId]} at prompt).");
            filesToApply = staged.Files
                .Where(f => f.Preview.HomeKitId is not { } home
                            || !held.Contains(home))
                .ToList();
        }

        foreach (var file in filesToApply)
        {
            var homeId = file.Preview.HomeKitId!.Value;
            if (!homeKitIds.Contains(homeId)) homeKitIds.Add(homeId);
            foreach (var kit in file.Kits)
            {
                var isHome = kit.KitId == homeId;
                var meta = isHome ? new AncestryKitRecord(
                    kit.KitId, kit.KitName, true,
                    file.Input.OwnerPersonId, file.Input.OwnerName,
                    file.Input.ManagerId, file.Input.ManagerName,
                    file.Input.Permission.ToString(), file.Input.Control.ToString())
                    : null;
                if (Store.RegisterKit(kit, meta) is { } warn) notes.Add(warn);
                if (_kits.Kit(kit.KitId) is null)
                {
                    _kits.RegisterKit(kit,
                        isHome ? file.Input.Control : KitControl.MatchOnly,
                        "ancestry-multi-kit-import");
                    registered++;
                }
                else existing++;
            }

            // Owner: explicit person, or create from owner name. A kit
            // already owned keeps its owner (preview blocked conflicts).
            Guid? ownerPersonId = file.Input.OwnerPersonId
                ?? _kits.MultiKit.PersonOfKit(homeId)?.PersonId;
            if (ownerPersonId is null && !string.IsNullOrWhiteSpace(file.Input.OwnerName))
                ownerPersonId = _kits.CreateOwner(
                    file.Input.OwnerName, homeId,
                    $"Ancestry multi-kit import of '{file.Preview.FileName}': " +
                    "owner asserted in import dialog.",
                    "ancestry-multi-kit-import").PersonId;
            else if (ownerPersonId is { } oid
                     && _kits.MultiKit.PersonOfKit(homeId) is null)
                _kits.LinkOwner(oid, homeId,
                    $"Ancestry multi-kit import of '{file.Preview.FileName}'.",
                    "ancestry-multi-kit-import");
            if (ownerPersonId is { } op && file.Input.MakePrimary)
                _kits.SetPrimaryKit(op, homeId, "ancestry-multi-kit-import");

            // Manager (support, != owner) at stated permission.
            var managerId = file.Input.ManagerId;
            if (managerId is null && !string.IsNullOrWhiteSpace(file.Input.ManagerName))
                // Same manager named across files in one batch (or a
                // prior import) is the same support manager; reuse the
                // registration instead of minting a second manager.
                managerId = _kits.Managers.FirstOrDefault(m =>
                        m.DisplayName.Equals(file.Input.ManagerName,
                            StringComparison.OrdinalIgnoreCase))?.ManagerId
                    ?? _kits.RegisterManager(file.Input.ManagerName,
                        actor: "ancestry-multi-kit-import").ManagerId;
            if (managerId is { } mid && ownerPersonId is { } ownerForManager)
                _kits.AssignSupport(mid, ownerForManager, file.Input.Permission,
                    "ancestry-multi-kit-import",
                    $"Supports kit from '{file.Preview.FileName}' import; " +
                    "manager is not the owner.", homeId);
            else if (managerId is not null)
                notes.Add($"{file.Preview.FileName}: manager chosen but no owner " +
                          "person; support assignment skipped.");

            _kits.RecordImport(homeId,
                $"Ancestry match list '{file.Preview.FileName}': " +
                $"{file.Matches.Count} matches, {file.Shared.Count} shared-match rows.",
                "ancestry-multi-kit-import");
        }

        var allMatches = filesToApply.SelectMany(f => f.Matches).ToList();
        var allShared = filesToApply.SelectMany(f => f.Shared).ToList();
        if (staged.Preview.AccessorPersonId is { } accessorId
            && ManualEntry is not null)
            foreach (var homeId in homeKitIds)
                ManualEntry.MarkImported(accessorId, homeId);
        var (added, updated, unchanged, _) = Store.MergeMatches(allMatches);
        var sharedAdded = Store.MergeShared(allShared);
        OnConfirmed?.Invoke(Store.Snapshot());
        return new AncestryMultiKitResult(
            previewId, filesToApply.Count, registered, existing,
            added, updated, unchanged, sharedAdded, homeKitIds, notes);
    }

    public bool Cancel(string previewId)
    {
        lock (_gate) return _staged.Remove(previewId);
    }

    /// <summary>Blind build for one home kit from imported observations:
    /// kit names/GUIDs only, proposals only, placed != accepted.</summary>
    public TreeBuildResult BuildBlind(Guid homeKitId) =>
        new DnaTreeBuilder().Build(homeKitId, Store.ToObservationSet(), _kits.MultiKit);

    // ---- parsing ------------------------------------------------------

    private ParsedFile Parse(AncestryKitFileInput input)
    {
        var warnings = new List<string>();
        var errors = new List<string>();
        var fileName = Path.GetFileName(input.FileName);
        var observed = input.ObservedUtc ?? _clock();
        var (delimiter, rows) = DelimitedRows.Parse(input.Content);
        if (rows.Count == 0)
            errors.Add("No data rows (header + at least one match row required).");

        Guid? homeId = input.HomeKitId ?? CsvImporters.HomeKitFromFilename(fileName);
        foreach (var (row, _) in rows)
        {
            var url = AncestryUrl.Match(Get(row, "URL"));
            if (url.Success)
            {
                homeId ??= ParseGuid(url.Groups["home"].Value);
                break;
            }
        }
        if (homeId is null)
            errors.Add("Home kit GUID unknown: supply it, use a " +
                       "'Test <guid>' filename, or include a URL column. " +
                       "Name alone never identifies a kit.");
        var homeName = input.HomeKitName ?? input.OwnerName ?? "Home kit";

        var kits = new Dictionary<Guid, KitObservation>();
        if (homeId is { } h)
            kits[h] = new KitObservation(h, homeName, DnaService.Ancestry, IsHomeKit: true);
        var matches = new List<AncestryMatchRecord>();
        var shared = new List<AncestrySharedMatchRecord>();
        var seenMatchGuids = new HashSet<Guid>();
        var skipped = 0;

        foreach (var (row, number) in rows)
        {
            var url = AncestryUrl.Match(Get(row, "URL"));
            var matchId = ParseGuid(First(row, "GUID", "Match GUID", "match_guid",
                    "MatchGuid", "kit_guid_match"))
                ?? (url.Success ? ParseGuid(url.Groups["match"].Value) : null);
            var name = First(row, "Match Name", "match_name", "Name",
                "Display Name", "display_name");
            var cm = ParseDouble(First(row, "Shared cM", "shared_cm",
                "Shared Centimorgans", "centimorgans", "cM"));
            var segments = ParseInt(First(row, "Shared Segments", "segments",
                "Segment Count", "segment_count")) ?? 0;
            if (matchId is null || cm is null || homeId is null)
            {
                skipped++;
                warnings.Add($"Row {number}: " +
                    (matchId is null ? "match GUID missing/unparseable"
                     : cm is null ? "shared cM missing/unparseable"
                     : "home kit unknown") +
                    "; kept out of observations (never keyed by name).");
                continue;
            }
            if (!seenMatchGuids.Add(matchId.Value))
            {
                skipped++;
                warnings.Add($"Row {number}: duplicate match GUID " +
                             $"{matchId.Value:D} in file; first row wins.");
                continue;
            }
            kits.TryAdd(matchId.Value, new KitObservation(
                matchId.Value, name.Length > 0 ? name : matchId.Value.ToString("D")[..8],
                DnaService.Ancestry));
            matches.Add(new AncestryMatchRecord(
                homeId.Value, matchId.Value, cm.Value, segments,
                ParseDouble(First(row, "Longest Segment cM", "Longest Segment",
                    "longest_cm", "longest_segment_cm")),
                NullIfEmpty(First(row, "Estimated Relationship",
                    "Possible Relationships", "relationship")),
                NullIfEmpty(First(row, "Match Side", "Side", "side")),
                fileName, observed));

            // Shared matches column(s), when present: GUID list
            // separated by ';' or '|'. Names cannot be keyed — warn.
            var sharedCell = First(row, "Shared Matches", "Shared Match GUIDs",
                "shared_match_guids", "shared_matches", "Shared Match");
            foreach (var token in sharedCell.Split([';', '|'],
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (ParseGuid(token) is { } sharedId)
                {
                    kits.TryAdd(sharedId, new KitObservation(
                        sharedId, sharedId.ToString("D")[..8], DnaService.Ancestry));
                    shared.Add(new AncestrySharedMatchRecord(
                        matchId.Value, sharedId, fileName, observed));
                }
                else
                    warnings.Add($"Row {number}: shared-match entry '{token}' " +
                                 "is not a GUID; not keyed by name, skipped.");
            }
        }

        var preview = new AncestryFilePreview(
            fileName, delimiter == '\t' ? "TSV" : "CSV", homeId,
            homeId is null ? null : homeName, rows.Count, matches.Count,
            shared.Count, skipped, warnings, errors);
        return new ParsedFile(input, preview, kits.Values.ToList(), matches, shared);
    }

    private static readonly Regex AncestryUrl = new(
        @"tests/(?<home>[0-9A-Fa-f-]{36})/match/(?<match>[0-9A-Fa-f-]{36})",
        RegexOptions.Compiled);

    private static Guid? ParseGuid(string? s) =>
        Guid.TryParse(s?.Trim(), out var g) ? g : null;
    private static double? ParseDouble(string s) =>
        double.TryParse(s.Trim(), NumberStyles.Any,
            CultureInfo.InvariantCulture, out var v) ? v : null;
    private static int? ParseInt(string s) =>
        int.TryParse(s.Trim(), NumberStyles.Any,
            CultureInfo.InvariantCulture, out var v) ? v : null;
    private static string? NullIfEmpty(string s) =>
        s.Trim().Length > 0 ? s.Trim() : null;
    private static string Get(IReadOnlyDictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var v) ? v : "";
    private static string First(
        IReadOnlyDictionary<string, string> row, params string[] keys)
    {
        foreach (var key in keys)
            if (row.TryGetValue(key, out var v) && v.Trim().Length > 0) return v;
        return "";
    }
}

/// <summary>CSV/TSV row parser: delimiter from the header line,
/// quoted cells, BOM tolerant. Raw fields kept by header name.</summary>
public static class DelimitedRows
{
    public static (char Delimiter,
        IReadOnlyList<(IReadOnlyDictionary<string, string> Row, int Number)> Rows)
        Parse(string content)
    {
        var lines = content.TrimStart('﻿')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd('\r')).Where(l => !l.StartsWith('#')).ToList();
        if (lines.Count < 2) return (',', []);
        var delimiter = lines[0].Contains('\t') ? '\t' : ',';
        var headers = Split(lines[0], delimiter).Select(h => h.Trim()).ToList();
        var result = new List<(IReadOnlyDictionary<string, string>, int)>();
        for (var i = 1; i < lines.Count; i++)
        {
            var cells = Split(lines[i], delimiter);
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < headers.Count; c++)
                row[headers[c]] = c < cells.Count ? cells[c].Trim() : "";
            result.Add((row, i + 1));
        }
        return (delimiter, result);
    }

    public static List<string> Split(string line, char delimiter)
    {
        var cells = new List<string>();
        var cell = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted && ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
            { cell.Append('"'); i++; }
            else if (ch == '"') quoted = !quoted;
            else if (ch == delimiter && !quoted)
            { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(ch);
        }
        cells.Add(cell.ToString());
        return cells;
    }
}
