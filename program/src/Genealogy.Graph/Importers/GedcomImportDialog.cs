// GEDCOM import dialog (project author, 2026-12-28: "same import dialog for
// GEDCOM"). Preview-first like kit import: parse (streaming, progress
// snapshots for a large full Ancestry export), report persons/families/
// living/DNA Markers/duplicates/warnings and, for an FTM subset-overlay,
// the merge outcome — without touching the current tree. Confirm
// installs full-replace or subset-overlay; Cancel discards.
//
// DNA Markers GUID linking is a dialog choice: on = exact GUID auto-link
// report (duplicate marker GUIDs reported, never linked; name never
// links); off = markers counted only, no linking performed/reported.
using Genealogy.Dna.TreeBuilder;
using Genealogy.Gedcom.Parsing;

namespace Genealogy.Graph.Importers;

public enum GedcomImportMode { Full, SubsetOverlay }

public enum GedcomSource { Ancestry, FamilyTreeMaker, Other }

public sealed record GedcomImportOptions(
    GedcomImportMode Mode = GedcomImportMode.Full,
    GedcomSource Source = GedcomSource.Ancestry,
    bool MaskLiving = true,
    bool LinkDnaMarkers = true,
    bool SameSourceXrefs = false,
    string Actor = "Project author (web UI)");

public sealed record GedcomImportCounts(
    int People, int Families, int Living, int DnaMarkers,
    int UniqueDnaMarkers, int DuplicateDnaMarkers,
    int MarkersMatchingKnownKits, int MarkersUnmatchedToKits,
    int DuplicatePeople, int Warnings);

public sealed record GedcomMarkerLinkReport(
    bool LinkingEnabled,
    IReadOnlyList<KitTreeLink> AutoLinked,
    IReadOnlyList<Guid> DuplicateMarkerGuids,
    IReadOnlyList<Guid> UnmatchedMarkerGuids,
    IReadOnlyList<string> Notes);

public sealed record GedcomImportPreview(
    string PreviewId,
    GedcomImportMode Mode,
    GedcomSource Source,
    string FileName,
    long FileSizeBytes,
    bool MaskLiving,
    bool LinkDnaMarkers,
    ImportProvenance Provenance,
    GedcomImportCounts Counts,
    IReadOnlyList<KitImportPreviewRow> Rows,
    IReadOnlyList<TreeLoadProgress> Progress,
    TreeMergeReport? OverlayPreview,
    GedcomMarkerLinkReport MarkerReport,
    IReadOnlyList<string> Warnings,
    bool CanConfirm,
    IReadOnlyList<string> Errors,
    // Protected-zip / FTM additions (2026-12-30).
    bool WasEncrypted = false,
    FtmProbeReport? FtmProbe = null);

public sealed record GedcomImportResult(
    string PreviewId,
    GedcomImportMode Mode,
    GedcomSource Source,
    string FileName,
    ImportProvenance Provenance,
    RealTreeLoadResult InstalledTree,
    TreeMergeReport? MergeReport,
    GedcomMarkerLinkReport MarkerReport,
    IReadOnlyList<TreeLoadProgress> Progress,
    IReadOnlyList<string> Notes);

/// <summary>Staging GEDCOM import behind the import dialog.</summary>
public sealed class GedcomImportService
{
    public const long MaxFileBytes = 200 * 1024 * 1024;
    private const int PreviewRowLimit = 20;

    private readonly Dictionary<string, Staged> _staged = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    private sealed record Staged(
        GedcomImportPreview Preview,
        GedcomImportOptions Options,
        RealTreeLoadResult? Loaded);

    /// <summary>Parse + report only; current tree is not changed.
    /// <paramref name="knownKits"/> enables the DNA Markers link report.</summary>
    public GedcomImportPreview Preview(byte[] content, string fileName,
        GedcomImportOptions options, RealTreeLoadResult? currentTree = null,
        IReadOnlyCollection<KitObservation>? knownKits = null,
        ZipPassword? password = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var wasEncrypted = GedcomContainer.IsEncrypted(content);
        // .ftm/.ftmb: probe report rides along; a .ged embedded in
        // an .ftmb still imports, a bare .ftm does not (schema is
        // proprietary — export GEDCOM from FTM for a full import).
        FtmProbeReport? ftmProbe = FtmProbe.IsFtmFileName(fileName)
            ? FtmProbe.ProbeBytes(content, fileName, password)
            : null;
        // .gdz GEDZIP / zip-wrapped .ged / protected zip / .ftmb
        // with embedded .ged: unwrap to the GEDCOM text. Wrong or
        // missing password throws before anything is parsed.
        try { content = GedcomContainer.ExtractGedcomBytes(content, password); }
        catch (Exception ex) when (ex is InvalidDataException
                                       or EncryptedZipException)
        {
            if (ftmProbe is null)
                throw new ArgumentException(ex.Message, nameof(content));
            // FTM file with no importable GEDCOM: preview carries
            // the probe + the reason; CanConfirm stays false.
            var ftmWarnings = new List<string>(ftmProbe.Notes);
            var ftmErrors = new List<string> { ex.Message };
            var ftmPreview = new GedcomImportPreview(
                Guid.NewGuid().ToString("N"), options.Mode, options.Source,
                Path.GetFileName(fileName), content.Length,
                options.MaskLiving, options.LinkDnaMarkers,
                new ImportProvenance($"ftm-probe-{options.Mode}",
                    Path.GetFileName(fileName),
                    ImportedUtc: DateTimeOffset.UtcNow),
                new GedcomImportCounts(0, 0, 0, 0, 0, 0, 0, 0, 0,
                    ftmWarnings.Count),
                [], [], null,
                new GedcomMarkerLinkReport(options.LinkDnaMarkers,
                    [], [], [], []),
                ftmWarnings, CanConfirm: false, ftmErrors,
                wasEncrypted, ftmProbe);
            lock (_gate)
                _staged[ftmPreview.PreviewId] =
                    new Staged(ftmPreview, options, null);
            return ftmPreview;
        }
        if (content.Length == 0)
            throw new ArgumentException("Uploaded file is empty.", nameof(content));
        if (content.Length > MaxFileBytes)
            throw new ArgumentException(
                $"File is {content.Length} bytes; GEDCOM import limit is {MaxFileBytes} bytes.",
                nameof(content));
        fileName = Path.GetFileName(fileName);

        var warnings = new List<string>();
        if (wasEncrypted)
            warnings.Add("Input was password-protected; it was decrypted "
                + "in memory/temp only. The password was not stored.");
        var errors = new List<string>();
        var progress = new List<TreeLoadProgress>();
        RealTreeLoadResult? loaded = null;

        var head = System.Text.Encoding.UTF8.GetString(
            content, 0, Math.Min(content.Length, 4096));
        if (ftmProbe is { Kind: FtmFileKind.Tree })
            errors.Add("Bare .ftm tree file: probe report attached, but "
                + "the FTM schema is not imported directly. Export "
                + "GEDCOM from Family Tree Maker for a full import.");
        if (!head.Contains("0 HEAD", StringComparison.OrdinalIgnoreCase)
            && !head.Contains("0 @", StringComparison.Ordinal))
            errors.Add("File does not look like GEDCOM (no 0 HEAD / level-0 records " +
                       "in the first bytes); nothing imported.");

        if (options.Source == GedcomSource.Ancestry
            && options.Mode == GedcomImportMode.SubsetOverlay)
            warnings.Add("Ancestry GEDCOM export is full-tree only; subset-overlay " +
                         "is normally for small FTM sets. Overlay will still merge " +
                         "by stable IDs/GUIDs, never name.");
        if (options.Mode == GedcomImportMode.SubsetOverlay && currentTree is null)
            errors.Add("Subset-overlay needs a current/full tree to overlay onto. " +
                       "Import the full tree first, then the FTM subset.");
        if (options.SameSourceXrefs && options.Mode == GedcomImportMode.Full)
            warnings.Add("Same-source xrefs only affects subset-overlay matching; " +
                         "ignored for a full import.");

        if (errors.Count == 0)
        {
            var temp = Path.Combine(Path.GetTempPath(),
                $"gedcom-import-{Guid.NewGuid():N}.ged");
            try
            {
                File.WriteAllBytes(temp, content);
                loaded = RealTreeLoader.LoadFileStreaming(temp,
                    new RealTreeOptions(MaskLiving: options.MaskLiving),
                    isSample: false,
                    progress: p =>
                    {
                        if (progress.Count == 0 || progress[^1].Fraction < 1)
                            progress.Add(p);
                    },
                    progressEveryRecords: 500);
                // Loader names the temp file; restore the real provenance.
                loaded = loaded with
                {
                    SourceName = fileName,
                    Provenance = new ImportProvenance(
                        $"gedcom-{options.Source}-{options.Mode}", fileName,
                        ImportedUtc: DateTimeOffset.UtcNow),
                };
                warnings.AddRange(loaded.Warnings);
                if (loaded.People.Count == 0)
                    errors.Add("GEDCOM parsed but contains no people; nothing to import.");
            }
            catch (Exception ex) when (ex is InvalidDataException
                                           or FormatException or IOException)
            {
                errors.Add($"GEDCOM parse failed: {ex.Message}");
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        var people = loaded?.People ?? [];
        var markerOwners = new Dictionary<Guid, List<RealTreePerson>>();
        foreach (var person in people)
            foreach (var guid in person.DnaMarkerGuids.Distinct())
            {
                if (!markerOwners.TryGetValue(guid, out var list))
                    markerOwners[guid] = list = [];
                list.Add(person);
            }
        var duplicateMarkers = markerOwners
            .Where(kv => kv.Value.Count > 1).Select(kv => kv.Key).ToList();
        foreach (var guid in duplicateMarkers)
            warnings.Add($"DNA Markers GUID {guid:D} is on " +
                         $"{markerOwners[guid].Count} tree persons " +
                         $"({string.Join(", ", markerOwners[guid].Select(p => p.Name))}); " +
                         "reported, never linked.");
        var duplicatePeople = people
            .SelectMany(p => p.IdentityKeys.Select(k => (Key: k, p.XrefId)))
            .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .Count(g => g.Select(x => x.XrefId).Distinct().Count() > 1)
            + people.GroupBy(p => p.XrefId, StringComparer.OrdinalIgnoreCase)
                .Count(g => g.Count() > 1);
        if (duplicatePeople > 0)
            warnings.Add($"{duplicatePeople} duplicate person identity key(s)/xref(s) " +
                         "inside the file; review before treating people as distinct.");
        if (options.MaskLiving && loaded is { LivingCount: > 0 })
            warnings.Add($"{loaded.LivingCount} living people will be masked " +
                         "(name/dates withheld) in this loaded tree; re-import " +
                         "unmasked if you need their details locally.");

        var knownByGuid = (knownKits ?? []).GroupBy(k => k.KitId)
            .ToDictionary(g => g.Key, g => g.First());
        var markerReport = BuildMarkerReport(options.LinkDnaMarkers,
            markerOwners, duplicateMarkers, knownByGuid);

        TreeMergeReport? overlayPreview = null;
        if (loaded is not null
            && options.Mode == GedcomImportMode.SubsetOverlay
            && currentTree is not null)
        {
            var (_, report) = TreeMerger.Overlay(currentTree, loaded,
                options.SameSourceXrefs);
            overlayPreview = report;
            warnings.AddRange(report.Conflicts.Select(c => $"Overlay conflict: {c}"));
        }

        var counts = new GedcomImportCounts(
            people.Count, loaded?.Families.Count ?? 0, loaded?.LivingCount ?? 0,
            loaded?.DnaMarkerCount ?? 0, markerOwners.Count, duplicateMarkers.Count,
            markerOwners.Keys.Count(knownByGuid.ContainsKey),
            markerOwners.Keys.Count(g => !knownByGuid.ContainsKey(g)
                                          && !duplicateMarkers.Contains(g)),
            duplicatePeople, warnings.Count);
        var rows = people.Take(PreviewRowLimit).Select(p =>
            new KitImportPreviewRow(new Dictionary<string, string?>
            {
                ["xref"] = p.XrefId, ["name"] = p.Name,
                ["birth"] = p.BirthDate, ["death"] = p.DeathDate,
                ["living"] = p.IsLiving ? "living" : "",
                ["dnaMarkerGuids"] = string.Join(", ", p.DnaMarkerGuids),
                ["picture"] = p.Status.Picture.ToString(),
                ["role"] = p.Status.Role.ToString(),
            })).ToList();

        var preview = new GedcomImportPreview(
            Guid.NewGuid().ToString("N"), options.Mode, options.Source, fileName,
            content.Length, options.MaskLiving, options.LinkDnaMarkers,
            loaded?.Provenance ?? new ImportProvenance(
                $"gedcom-{options.Source}-{options.Mode}", fileName,
                ImportedUtc: DateTimeOffset.UtcNow),
            counts, rows, progress, overlayPreview, markerReport, warnings,
            CanConfirm: errors.Count == 0 && loaded is not null, errors,
            wasEncrypted, ftmProbe);
        lock (_gate) _staged[preview.PreviewId] = new Staged(preview, options, loaded);
        return preview;
    }

    /// <summary>Install a staged preview once: full replaces the current
    /// tree; subset-overlay merges onto it by stable IDs/GUIDs.</summary>
    public GedcomImportResult Confirm(string previewId,
        RealTreeLoadResult? currentTree,
        IReadOnlyCollection<KitObservation>? knownKits = null)
    {
        Staged staged;
        lock (_gate)
        {
            if (!_staged.Remove(previewId, out staged!))
                throw new ArgumentException(
                    "Unknown or already-used GEDCOM import preview; preview the file again.",
                    nameof(previewId));
        }
        var (preview, options, loaded) = staged;
        if (!preview.CanConfirm || loaded is null)
            throw new InvalidOperationException(
                "Preview has errors and cannot be confirmed: " +
                string.Join(" ", preview.Errors));

        var notes = new List<string>(preview.Warnings);
        RealTreeLoadResult installed;
        TreeMergeReport? mergeReport = null;
        if (options.Mode == GedcomImportMode.SubsetOverlay)
        {
            if (currentTree is null)
                throw new InvalidOperationException(
                    "Subset-overlay needs a current/full tree; import the full tree first.");
            (installed, mergeReport) = TreeMerger.Overlay(
                currentTree, loaded, options.SameSourceXrefs);
            notes.Add($"FTM subset overlay: {mergeReport.MatchedPeople} matched, " +
                      $"{mergeReport.AddedPeople} added people; " +
                      $"{mergeReport.Conflicts.Count} conflicts (base kept). " +
                      "Merge by stable IDs/GUIDs, never name alone.");
        }
        else
        {
            installed = loaded;
            notes.Add(currentTree is null
                ? "Full GEDCOM installed as the current tree."
                : "Full GEDCOM replaced the previous current tree.");
        }

        // Rebuild the marker report against the installed tree + kits
        // known at confirm time (overlay may have added marker persons).
        var markerOwners = new Dictionary<Guid, List<RealTreePerson>>();
        foreach (var person in installed.People)
            foreach (var guid in person.DnaMarkerGuids.Distinct())
            {
                if (!markerOwners.TryGetValue(guid, out var list))
                    markerOwners[guid] = list = [];
                list.Add(person);
            }
        var duplicates = markerOwners.Where(kv => kv.Value.Count > 1)
            .Select(kv => kv.Key).ToList();
        var knownByGuid = (knownKits ?? []).GroupBy(k => k.KitId)
            .ToDictionary(g => g.Key, g => g.First());
        var markerReport = BuildMarkerReport(options.LinkDnaMarkers,
            markerOwners, duplicates, knownByGuid);
        notes.AddRange(markerReport.Notes);

        return new GedcomImportResult(preview.PreviewId, options.Mode,
            options.Source, preview.FileName, preview.Provenance, installed,
            mergeReport, markerReport, preview.Progress, notes);
    }

    public bool Cancel(string previewId)
    {
        lock (_gate) return _staged.Remove(previewId);
    }

    private static GedcomMarkerLinkReport BuildMarkerReport(bool enabled,
        Dictionary<Guid, List<RealTreePerson>> markerOwners,
        List<Guid> duplicates,
        Dictionary<Guid, KitObservation> knownByGuid)
    {
        if (!enabled)
            return new GedcomMarkerLinkReport(false, [], duplicates,
                markerOwners.Keys.Where(g => !duplicates.Contains(g)).ToList(),
                [$"DNA Markers linking OFF: {markerOwners.Count} unique marker " +
                 "GUID(s) counted only; no kit-to-person links made or reported."]);
        var autoLinked = new List<KitTreeLink>();
        foreach (var (guid, owners) in markerOwners)
        {
            if (owners.Count != 1) continue; // duplicate: never link
            if (!knownByGuid.TryGetValue(guid, out var kit)) continue;
            autoLinked.Add(new KitTreeLink(guid, kit.KitName,
                owners[0].XrefId, owners[0].Name, "DNA-Markers-GUID"));
        }
        var unmatched = markerOwners.Keys
            .Where(g => !knownByGuid.ContainsKey(g) && !duplicates.Contains(g))
            .OrderBy(g => g).ToList();
        return new GedcomMarkerLinkReport(true, autoLinked, duplicates, unmatched,
        [
            $"DNA Markers linking ON: {autoLinked.Count} exact-GUID auto-link(s), " +
            $"{unmatched.Count} marker GUID(s) with no known kit, " +
            $"{duplicates.Count} duplicate marker GUID(s) not linked. " +
            "Name-only linking is never performed.",
        ]);
    }
}
