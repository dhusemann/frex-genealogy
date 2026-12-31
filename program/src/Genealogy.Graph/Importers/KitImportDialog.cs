// Kit management import dialog (project author, 2026-12-28: "kit management
// should have some type of import dialog").
//
// Two-step, preview-first: Preview parses the uploaded file and reports
// counts / rows / warnings / duplicate GUIDs WITHOUT changing the kit
// registry. Confirm applies exactly that staged preview (one-shot);
// Cancel discards it. Nothing is imported from a preview alone.
//
// Formats: Ancestry match CSV, ThruLines CSV, generic DNA CSV
// (kit_guid/match_guid), GEDCOM (DNA Markers GUID facts), Python
// clustering SQLite, and raw (quarantined inventory, never guessed).
// Duplicate GUIDs are never merged or renamed: existing kits are
// skipped (default) or refreshed (import date/audit only), and a kit
// already owned by a different person blocks owner reassignment.
using System.Text;
using Genealogy.Dna.KitManagement;
using Genealogy.Gedcom.Parsing;
using Genealogy.Dna.TreeBuilder;

namespace Genealogy.Graph.Importers;

public enum KitImportFormat
{
    Auto, AncestryMatchCsv, ThruLinesCsv, GenericDnaCsv,
    Gedcom, PythonSqlite, Raw,
    /// <summary>.ftm/.ftmb probe only; no kits imported.</summary>
    FtmProbe,
}

/// <summary>What Confirm does with a GUID that is already registered.</summary>
public enum DuplicateGuidPolicy
{
    /// <summary>Leave the existing kit untouched (default).</summary>
    SkipExisting,

    /// <summary>Record the import again (last-import date + audit).
    /// Name/service/owner are still never overwritten.</summary>
    RefreshExisting,
}

/// <summary>Dialog choices: service, owner/person, manager (support,
/// != owner), permission, primary, duplicate handling.</summary>
public sealed record KitImportOptions(
    DnaService Service = DnaService.Unknown,
    Guid? OwnerPersonId = null,
    string? OwnerName = null,
    Guid? ManagerId = null,
    string? ManagerName = null,
    KitPermission Permission = KitPermission.ViewOnly,
    bool MakePrimary = false,
    Guid? HomeKitId = null,
    string? HomeKitName = null,
    KitImportFormat Format = KitImportFormat.Auto,
    DuplicateGuidPolicy DuplicatePolicy = DuplicateGuidPolicy.SkipExisting,
    string Actor = "Project author (web UI)");

public sealed record KitImportCounts(
    int Rows, int Kits, int NewKits, int ExistingKits,
    int DuplicateGuidsInFile, int Matches, int People, int Warnings);

public sealed record KitImportPreviewRow(
    IReadOnlyDictionary<string, string?> Fields);

public sealed record KitImportPreview(
    string PreviewId,
    KitImportFormat RequestedFormat,
    KitImportFormat DetectedFormat,
    string FileName,
    long FileSizeBytes,
    ImportProvenance Provenance,
    KitImportCounts Counts,
    IReadOnlyList<KitImportPreviewRow> Rows,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Guid> NewKitGuids,
    IReadOnlyList<Guid> ExistingKitGuids,
    IReadOnlyList<Guid> DuplicateKitGuids,
    Guid? HomeKitId,
    bool CanConfirm,
    IReadOnlyList<string> Errors);

public sealed record KitImportResult(
    string PreviewId,
    KitImportFormat DetectedFormat,
    string FileName,
    ImportProvenance Provenance,
    int KitsRegistered,
    int KitsSkippedExisting,
    int KitsRefreshed,
    int MatchesObserved,
    Guid? OwnerPersonId,
    Guid? ManagerId,
    Guid? HomeKitId,
    bool MadePrimary,
    IReadOnlyList<string> Notes);

/// <summary>Staging import service behind the kit-management import
/// dialog. Preview mutates nothing; Confirm is one-shot; Cancel
/// discards the staged preview.</summary>
public sealed class KitImportService
{
    public const long MaxFileBytes = 50 * 1024 * 1024;
    private const int PreviewRowLimit = 20;

    private readonly KitManager _kits;
    private readonly Dictionary<string, Staged> _staged = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public KitImportService(KitManager kits) => _kits = kits;

    private sealed record Staged(
        KitImportPreview Preview,
        KitImportOptions Options,
        IReadOnlyList<KitObservation> Kits,
        int Matches,
        // GEDCOM only: unique DNA Markers GUID -> tree person name.
        IReadOnlyDictionary<Guid, string> GedcomMarkerPeople);

    /// <summary>Parse + report only. The registry is not changed.</summary>
    public KitImportPreview Preview(byte[] content, string fileName,
        KitImportOptions options, ZipPassword? password = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (content.Length == 0)
            throw new ArgumentException("Uploaded file is empty.", nameof(content));
        if (content.Length > MaxFileBytes)
            throw new ArgumentException(
                $"File is {content.Length} bytes; import limit is {MaxFileBytes} bytes.",
                nameof(content));
        fileName = Path.GetFileName(fileName);

        var warnings = new List<string>();
        var errors = new List<string>();
        var format = options.Format == KitImportFormat.Auto
            ? Detect(content, fileName)
            : options.Format;

        var kits = new List<KitObservation>();
        var rows = new List<KitImportPreviewRow>();
        var occurrences = new List<Guid>();
        var markerPeople = new Dictionary<Guid, string>();
        var rowCount = 0;
        var matchCount = 0;
        var peopleCount = 0;

        try
        {
            switch (format)
            {
                case KitImportFormat.AncestryMatchCsv:
                case KitImportFormat.ThruLinesCsv:
                {
                    var csv = DecodeText(content);
                    var homeName = options.HomeKitName ?? options.OwnerName ?? "Home kit";
                    var (records, obs, parseWarnings) = format == KitImportFormat.AncestryMatchCsv
                        ? Unpack(CsvImporters.ImportAncestryMatches(
                            csv, fileName, options.HomeKitId, homeName))
                        : Unpack(CsvImporters.ImportThruLines(
                            csv, fileName, options.HomeKitId, homeName));
                    warnings.AddRange(parseWarnings);
                    rowCount = records.Count;
                    rows = records.Take(PreviewRowLimit)
                        .Select(r => new KitImportPreviewRow(
                            r.ToDictionary(kv => kv.Key, kv => (string?)kv.Value)))
                        .ToList();
                    kits = Retag(obs?.Kits ?? [], options.Service);
                    matchCount = obs?.Matches.Count ?? 0;
                    occurrences = (obs?.Matches ?? []).Select(m => m.KitBId).ToList();
                    break;
                }
                case KitImportFormat.GenericDnaCsv:
                {
                    var obs = DnaCsvImporter.ImportMatches(
                        DecodeText(content), options.HomeKitId);
                    rowCount = obs.Matches.Count;
                    matchCount = obs.Matches.Count;
                    rows = obs.Matches.Take(PreviewRowLimit).Select(m =>
                        Row(("kit", obs.NameOf(m.KitAId)), ("kitGuid", m.KitAId.ToString("D")),
                            ("match", obs.NameOf(m.KitBId)),
                            ("matchGuid", m.KitBId.ToString("D")),
                            ("sharedCm", m.SharedCentimorgans.ToString("0.##")),
                            ("segments", m.SegmentCount.ToString()))).ToList();
                    kits = Retag(obs.Kits, options.Service);
                    occurrences = obs.Matches.Select(m => m.KitBId).ToList();
                    break;
                }
                case KitImportFormat.Gedcom:
                {
                    // .gdz/.zip/protected zip/.ftmb-with-.ged unwrap;
                    // wrong/missing password errors, nothing parsed.
                    var gedcomBytes = GedcomContainer.ExtractGedcomBytes(
                        content, password);
                    if (GedcomContainer.IsEncrypted(content))
                        warnings.Add("Input was password-protected; "
                            + "decrypted in memory/temp only, password "
                            + "not stored.");
                    var result = WithTempFile(gedcomBytes, ".ged",
                        path => GedcomWorkedDataInterpreter.InterpretFile(path));
                    warnings.AddRange(result.Warnings);
                    rowCount = result.Records.Count;
                    peopleCount = result.Records.Count;
                    rows = result.Records.Take(PreviewRowLimit).Select(r => Row(
                        ("xref", r.Value.XrefId), ("name", r.Value.Name),
                        ("dnaMarkerGuids", string.Join(", ", r.Value.DnaMarkerGuids)),
                        ("picture", r.Value.Status.Picture.ToString()),
                        ("role", r.Value.Status.Role.ToString()))).ToList();
                    foreach (var record in result.Records)
                        foreach (var guid in record.Value.DnaMarkerGuids)
                        {
                            occurrences.Add(guid);
                            if (markerPeople.TryGetValue(guid, out var other)
                                && other != record.Value.Name)
                                warnings.Add(
                                    $"DNA Markers GUID {guid:D} appears on both " +
                                    $"'{other}' and '{record.Value.Name}'; it will be " +
                                    "registered but NOT linked to either person.");
                            else
                                markerPeople[guid] = record.Value.Name;
                        }
                    // Duplicate-marker GUIDs: registered, never linked.
                    foreach (var dup in occurrences.GroupBy(g => g)
                                 .Where(g => g.Count() > 1).Select(g => g.Key))
                        markerPeople.Remove(dup);
                    kits = occurrences.Distinct().Select(guid => new KitObservation(
                        guid,
                        markerPeople.GetValueOrDefault(guid) ?? $"DNA Markers {guid:D}"[..20],
                        options.Service)).ToList();
                    if (options.Service == DnaService.Unknown)
                        warnings.Add("No service chosen; DNA Markers kits will " +
                                     "register as Unknown service.");
                    break;
                }
                case KitImportFormat.PythonSqlite:
                {
                    var result = WithTempFile(content, ".db",
                        PythonSqliteImporter.Import);
                    warnings.AddRange(result.Warnings);
                    rowCount = result.Tables.Values.Sum(t => t.Count);
                    rows = result.Tables.Take(PreviewRowLimit).Select(t => Row(
                        ("table", t.Key), ("rows", t.Value.Count.ToString()),
                        ("known", result.UnknownTables.Contains(t.Key) ? "unknown (kept raw)" : "known")))
                        .ToList();
                    if (result.UnknownTables.Count > 0)
                        warnings.Add("Unknown tables kept raw, not interpreted: " +
                                     string.Join(", ", result.UnknownTables));
                    kits = result.Observations.Kits.ToList();
                    matchCount = result.Observations.Matches.Count;
                    occurrences = kits.Select(k => k.KitId).ToList();
                    break;
                }
                case KitImportFormat.FtmProbe:
                {
                    var probe = FtmProbe.ProbeBytes(content, fileName, password);
                    warnings.AddRange(probe.Notes);
                    rowCount = probe.Tables.Count;
                    rows = probe.Tables.Take(PreviewRowLimit).Select(t => Row(
                        ("table", t.Name), ("kind", t.Kind),
                        ("rows", t.RowCount?.ToString() ?? "?"),
                        ("columns", string.Join(", ", t.Columns)))).ToList();
                    if (probe.EmbeddedGedcomEntry is { } embedded)
                        warnings.Add($"Embedded GEDCOM '{embedded}' exists; "
                            + "re-preview with format Gedcom to import "
                            + "its DNA Markers kits.");
                    errors.Add("FTM file is probe-only here; no kits "
                        + "imported. Export GEDCOM from Family Tree "
                        + "Maker for DNA Markers kit import.");
                    break;
                }
                default: // Raw: quarantined inventory, never guessed.
                {
                    format = KitImportFormat.Raw;
                    var text = TryDecodeText(content);
                    var lines = text?.Split('\n',
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        ?? [];
                    rowCount = lines.Length;
                    rows = lines.Take(PreviewRowLimit)
                        .Select((line, i) => Row(("line", (i + 1).ToString()),
                            ("text", line.Length > 160 ? line[..160] + "…" : line)))
                        .ToList();
                    warnings.Add("Raw/unrecognised format: file is inventoried only, " +
                                 "not parsed into kits or matches. Choose a format " +
                                 "explicitly if this is a known export.");
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException
                                       or ArgumentException or EncryptedZipException
                                       or Microsoft.Data.Sqlite.SqliteException)
        {
            errors.Add($"Could not parse as {format}: {ex.Message}");
        }

        // Dialog-supplied home kit: explicit assertion, registered on
        // confirm even when the file itself does not name it.
        var homeKitId = options.HomeKitId
            ?? kits.FirstOrDefault(k => k.IsHomeKit)?.KitId
            ?? (kits.Count == 1 ? kits[0].KitId : null);
        if (options.HomeKitId is { } supplied && kits.All(k => k.KitId != supplied))
        {
            kits.Add(new KitObservation(supplied,
                options.HomeKitName ?? options.OwnerName ?? "Home kit",
                options.Service, IsHomeKit: true));
            if (format != KitImportFormat.Raw)
                warnings.Add($"Home kit {supplied:D} was supplied in the dialog " +
                             "but is not in the file; it will still be registered.");
        }
        else if (homeKitId is { } home)
        {
            kits = kits.Select(k => k.KitId == home
                ? k with
                {
                    IsHomeKit = true,
                    KitName = options.HomeKitName ?? k.KitName,
                    Service = options.Service == DnaService.Unknown
                        ? k.Service : options.Service,
                }
                : k).ToList();
        }

        var distinctKits = kits.GroupBy(k => k.KitId).Select(g => g.First()).ToList();
        var duplicateGuids = occurrences.GroupBy(g => g)
            .Where(g => g.Count() > 1).Select(g => g.Key).Distinct().ToList();
        if (duplicateGuids.Count > 0)
            warnings.Add($"{duplicateGuids.Count} GUID(s) occur more than once in " +
                         "the file; first occurrence wins, duplicates never merge kits.");
        var existing = distinctKits.Where(k => _kits.Kit(k.KitId) is not null).ToList();
        var fresh = distinctKits.Where(k => _kits.Kit(k.KitId) is null).ToList();
        foreach (var kit in existing)
            if (_kits.Kit(kit.KitId)!.KitName != kit.KitName)
                warnings.Add($"GUID {kit.KitId:D} already registered as " +
                             $"'{_kits.Kit(kit.KitId)!.KitName}'; file name " +
                             $"'{kit.KitName}' will NOT rename it.");

        if (options.OwnerPersonId is { } ownerId
            && _kits.MultiKit.Person(ownerId) is null)
            errors.Add($"Owner person {ownerId:D} does not exist; pick an existing " +
                       "person or enter a new owner name.");
        if (options.ManagerId is { } managerId && _kits.Manager(managerId) is null)
            errors.Add($"Manager {managerId:D} does not exist; pick an existing " +
                       "manager or enter a new manager name.");
        if (homeKitId is { } homeId
            && _kits.MultiKit.PersonOfKit(homeId) is { } currentOwner)
        {
            if (options.OwnerPersonId is { } wanted && wanted != currentOwner.PersonId)
                errors.Add($"Home kit already belongs to '{currentOwner.DisplayName}'; " +
                           "import cannot reassign ownership. Cancel and review the link.");
            else if (!string.IsNullOrWhiteSpace(options.OwnerName))
                errors.Add($"Home kit already belongs to '{currentOwner.DisplayName}'; " +
                           "a new owner name cannot take it over (name is not identity).");
        }
        if ((options.ManagerId is not null
             || !string.IsNullOrWhiteSpace(options.ManagerName))
            && homeKitId is null)
            warnings.Add("Manager chosen but no home/owner kit identified; " +
                         "support assignment will be skipped on confirm.");
        if (homeKitId is null && distinctKits.Count > 1)
            warnings.Add("No home kit identified (file does not mark one); kits " +
                         "register unowned unless you supply the home kit GUID.");

        var provenance = new ImportProvenance(
            format.ToString(), fileName, ImportedUtc: DateTimeOffset.UtcNow);
        var preview = new KitImportPreview(
            Guid.NewGuid().ToString("N"), options.Format, format, fileName,
            content.Length, provenance,
            new KitImportCounts(rowCount, distinctKits.Count, fresh.Count,
                existing.Count, duplicateGuids.Count, matchCount, peopleCount,
                warnings.Count),
            rows, warnings,
            fresh.Select(k => k.KitId).ToList(),
            existing.Select(k => k.KitId).ToList(),
            duplicateGuids, homeKitId,
            CanConfirm: errors.Count == 0, errors);
        lock (_gate)
            _staged[preview.PreviewId] = new Staged(
                preview, options, distinctKits, matchCount, markerPeople);
        return preview;
    }

    /// <summary>Apply a staged preview exactly once.</summary>
    public KitImportResult Confirm(string previewId)
    {
        Staged staged;
        lock (_gate)
        {
            if (!_staged.Remove(previewId, out staged!))
                throw new ArgumentException(
                    "Unknown or already-used import preview; preview the file again.",
                    nameof(previewId));
        }
        var (preview, options, kits, matches, markerPeople) = staged;
        if (!preview.CanConfirm)
            throw new InvalidOperationException(
                "Preview has errors and cannot be confirmed: " +
                string.Join(" ", preview.Errors));
        var notes = new List<string>(preview.Warnings);
        var detail = $"Kit import dialog: {preview.DetectedFormat} from " +
                     $"'{preview.FileName}' ({preview.FileSizeBytes} bytes), " +
                     $"provenance {preview.Provenance.SourceFormat}/" +
                     $"{preview.Provenance.SourceName}.";
        var registered = 0;
        var skipped = 0;
        var refreshed = 0;
        foreach (var kit in kits)
        {
            var isHome = kit.KitId == preview.HomeKitId;
            if (_kits.Kit(kit.KitId) is not null)
            {
                if (options.DuplicatePolicy == DuplicateGuidPolicy.RefreshExisting)
                {
                    _kits.RecordImport(kit.KitId, detail + " Duplicate GUID refreshed.",
                        options.Actor);
                    refreshed++;
                }
                else skipped++;
                continue;
            }
            _kits.RegisterKit(kit,
                isHome && options.Permission == KitPermission.Controlled
                    ? KitControl.Controlled
                    : KitControl.MatchOnly,
                options.Actor);
            _kits.RecordImport(kit.KitId, detail, options.Actor);
            registered++;
        }

        Guid? ownerPersonId = null;
        if (preview.HomeKitId is { } homeId)
        {
            var current = _kits.MultiKit.PersonOfKit(homeId);
            if (current is not null)
                ownerPersonId = current.PersonId;
            else if (options.OwnerPersonId is { } wanted)
                ownerPersonId = _kits.LinkOwner(wanted, homeId,
                    $"Explicit confirmation in kit import dialog. {detail}",
                    options.Actor).PersonId;
            else if (!string.IsNullOrWhiteSpace(options.OwnerName))
                ownerPersonId = _kits.CreateOwner(options.OwnerName.Trim(), homeId,
                    $"Owner named in kit import dialog. {detail}",
                    options.Actor).PersonId;
            _kits.SyncOwnersFromRegistry();
        }

        // GEDCOM DNA Markers: link each unique marker GUID to its tree
        // person (explicit confirm is the confirmation). Duplicates and
        // already-owned kits are never relinked.
        foreach (var (guid, personName) in markerPeople)
        {
            if (guid == preview.HomeKitId && ownerPersonId is not null) continue;
            if (_kits.MultiKit.PersonOfKit(guid) is not null) continue;
            if (_kits.Kit(guid) is null) continue;
            _kits.CreateOwner(personName, guid,
                $"GEDCOM DNA Markers GUID link confirmed in kit import dialog. {detail}",
                options.Actor);
        }
        _kits.SyncOwnersFromRegistry();

        var madePrimary = false;
        if (options.MakePrimary && ownerPersonId is { } owner
            && preview.HomeKitId is { } primaryKit)
        {
            _kits.SetPrimaryKit(owner, primaryKit, options.Actor);
            madePrimary = true;
        }

        Guid? managerId = null;
        if (ownerPersonId is { } supportedPerson
            && preview.HomeKitId is { } supportedKit
            && (options.ManagerId is not null
                || !string.IsNullOrWhiteSpace(options.ManagerName)))
        {
            var manager = options.ManagerId is { } existingManager
                ? _kits.Manager(existingManager)!
                : _kits.RegisterManager(options.ManagerName!.Trim(),
                    actor: options.Actor);
            managerId = manager.ManagerId;
            _kits.AssignSupport(manager.ManagerId, supportedPerson,
                options.Permission, options.Actor,
                $"Assigned in kit import dialog. {detail} " +
                "(Manager supports the kit; manager is not the owner.)",
                supportedKit);
        }
        else if (options.ManagerId is not null
                 || !string.IsNullOrWhiteSpace(options.ManagerName))
            notes.Add("Manager support not assigned: no owner/home kit to support.");

        if (preview.DetectedFormat == KitImportFormat.Raw && kits.Count == 0)
            notes.Add("Raw file inventoried only; nothing registered. " +
                      "Supply a home kit GUID/owner to register a kit from it.");
        notes.Add("Import records intent/provenance only; no external site was edited.");

        return new KitImportResult(preview.PreviewId, preview.DetectedFormat,
            preview.FileName, preview.Provenance, registered, skipped, refreshed,
            matches, ownerPersonId, managerId, preview.HomeKitId, madePrimary, notes);
    }

    /// <summary>Discard a staged preview. Returns false if unknown/used.</summary>
    public bool Cancel(string previewId)
    {
        lock (_gate) return _staged.Remove(previewId);
    }

    private static KitImportFormat Detect(byte[] content, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is ".ged" or ".gedcom") return KitImportFormat.Gedcom;
        if (ext is ".gdz" or ".zip") return KitImportFormat.Gedcom;
        if (ext is ".ftm") return KitImportFormat.FtmProbe;
        if (ext is ".ftmb")
        {
            // Backup with an embedded .ged imports as GEDCOM;
            // tree-only backup is probe-only.
            var info = ProtectedZip.InspectBytes(content);
            return info is not null && info.Entries.Any(e =>
                    e.Extension is ".ged" or ".gedcom")
                ? KitImportFormat.Gedcom
                : KitImportFormat.FtmProbe;
        }
        if (ext is ".db" or ".sqlite" or ".sqlite3") return KitImportFormat.PythonSqlite;
        if (content.Length >= 16
            && Encoding.ASCII.GetString(content, 0, 15) == "SQLite format 3")
            return KitImportFormat.PythonSqlite;
        var text = TryDecodeText(content);
        if (text is null) return KitImportFormat.Raw;
        var firstLines = text.TrimStart('﻿').Split('\n').Take(5)
            .Select(l => l.Trim()).ToList();
        if (firstLines.Any(l => l.StartsWith("0 HEAD", StringComparison.OrdinalIgnoreCase)))
            return KitImportFormat.Gedcom;
        var headers = CsvRows.Split(firstLines.FirstOrDefault() ?? "")
            .Select(h => h.Trim()).ToList();
        return PythonInboxImporter.Classify(fileName, headers) switch
        {
            InboxFileKind.AncestryMatches => KitImportFormat.AncestryMatchCsv,
            InboxFileKind.ThruLines => KitImportFormat.ThruLinesCsv,
            InboxFileKind.GenericDnaCsv => KitImportFormat.GenericDnaCsv,
            _ => KitImportFormat.Raw,
        };
    }

    private static (List<IReadOnlyDictionary<string, string>> Records,
        DnaObservationSet? Observations, IReadOnlyList<string> Warnings)
        Unpack<T>(ImportResult<T> result) =>
        (result.Records.Select(r => r.RawFields).ToList(),
            result.Observations, result.Warnings);

    private static List<KitObservation> Retag(
        IReadOnlyList<KitObservation> kits, DnaService service) =>
        service == DnaService.Unknown
            ? kits.ToList()
            : kits.Select(k => k with { Service = service }).ToList();

    private static KitImportPreviewRow Row(
        params (string Key, string? Value)[] fields) =>
        new(fields.ToDictionary(f => f.Key, f => f.Value));

    private static string DecodeText(byte[] content) =>
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true).GetString(content).TrimStart('﻿');

    private static string? TryDecodeText(byte[] content)
    {
        try { return DecodeText(content); }
        catch (DecoderFallbackException) { return null; }
    }

    private static T WithTempFile<T>(byte[] content, string extension,
        Func<string, T> read)
    {
        var path = Path.Combine(Path.GetTempPath(),
            $"kit-import-{Guid.NewGuid():N}{extension}");
        try
        {
            File.WriteAllBytes(path, content);
            return read(path);
        }
        finally
        {
            // SQLite importer uses Pooling=false, so no pooled handle
            // keeps this file locked on Windows.
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
