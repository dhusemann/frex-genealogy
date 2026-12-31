// Vendor-direct import preview dialog service: preview parses
// the vendor file and reports counts/loss/warnings WITHOUT
// changing the current tree; confirm installs the staged result
// once (projected to the tree view, living masked by default);
// cancel discards. Vendor files are never written.
using Genealogy.Gedcom.Parsing;

namespace Genealogy.Graph.Importers.Vendor;

public sealed record VendorImportPreview(
    string PreviewId,
    VendorKind Vendor,
    string FileName,
    long FileSizeBytes,
    bool WasEncrypted,
    int People,
    int Families,
    int Events,
    int Places,
    int Living,
    int Witnesses,
    int Citations,
    int Flags,
    IReadOnlyList<VendorLossEntry> Loss,
    IReadOnlyList<string> Warnings,
    bool CanConfirm,
    IReadOnlyList<string> Errors);

public sealed record VendorImportConfirmResult(
    string PreviewId,
    VendorKind Vendor,
    string FileName,
    RealTreeLoadResult InstalledTree,
    IReadOnlyList<VendorLossEntry> Loss,
    IReadOnlyList<string> Notes);

public sealed class VendorImportService
{
    public const long MaxFileBytes = 200 * 1024 * 1024;

    private readonly Dictionary<string, Staged> _staged =
        new(StringComparer.Ordinal);
    private readonly object _gate = new();

    private sealed record Staged(
        VendorImportPreview Preview, VendorImportResult? Result);

    /// <summary>Detect vendor kind from filename + content.</summary>
    public static VendorKind? Detect(byte[] content, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is ".rmtree" or ".rmgc") return VendorKind.RootsMagic;
        if (ext is ".ftm" or ".ftmb") return VendorKind.FamilyTreeMaker;
        if (ext is ".fh_proj") return VendorKind.FamilyHistorian;
        if (ext is ".pjc" or ".dbf") return VendorKind.Tmg;
        var info = ProtectedZip.InspectBytes(content);
        if (info is not null)
        {
            if (info.Entries.Any(e => e.Extension is ".pjc" or ".dbf"))
                return VendorKind.Tmg;
            if (info.Entries.Any(e => e.Extension is ".ftm"))
                return VendorKind.FamilyTreeMaker;
            if (info.Entries.Any(e => e.Extension is ".ged" or ".gedcom"))
                return VendorKind.FamilyHistorian;
            return null;
        }
        if (ext is ".ged" or ".gedcom") return VendorKind.FamilyHistorian;
        if (SqliteVendorDb.LooksSqlite(content))
            return VendorKind.RootsMagic;
        return null;
    }

    public VendorImportPreview Preview(
        byte[] content, string fileName,
        VendorKind? vendor = null, ZipPassword? password = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (content.Length == 0)
            throw new ArgumentException(
                "Uploaded file is empty.", nameof(content));
        if (content.Length > MaxFileBytes)
            throw new ArgumentException(
                $"File is {content.Length} bytes; vendor import limit "
                + $"is {MaxFileBytes} bytes.", nameof(content));
        fileName = Path.GetFileName(fileName);
        var kind = vendor ?? Detect(content, fileName)
            ?? throw new ArgumentException(
                "Could not detect vendor format from filename/content "
                + "(.rmtree, .ftm/.ftmb, TMG zip/.pjc, FH .ged). "
                + "Nothing imported.", nameof(content));
        var wasEncrypted = GedcomContainer.IsEncrypted(content);
        VendorImportResult? result = null;
        var errors = new List<string>();
        try
        {
            result = kind switch
            {
                VendorKind.Tmg => TmgReader.ReadZip(
                    content, fileName, password),
                VendorKind.RootsMagic => RootsMagicReader.ReadBytes(
                    content, fileName),
                VendorKind.FamilyHistorian =>
                    FamilyHistorianReader.ReadBytes(
                        content, fileName, password),
                VendorKind.FamilyTreeMaker => FtmVendorReader.ReadBytes(
                    content, fileName, password),
                _ => throw new ArgumentOutOfRangeException(nameof(vendor)),
            };
            if (result.People.Count == 0)
                errors.Add("Vendor file parsed but contains no people; "
                    + "nothing to import.");
        }
        catch (Exception ex) when (ex is InvalidDataException
                                       or EncryptedZipException
                                       or Microsoft.Data.Sqlite.SqliteException)
        {
            errors.Add(ex.Message);
        }
        var preview = new VendorImportPreview(
            Guid.NewGuid().ToString("N"), kind, fileName,
            content.Length, wasEncrypted,
            result?.People.Count ?? 0, result?.Families.Count ?? 0,
            result?.Events.Count ?? 0, result?.Places.Count ?? 0,
            result?.LivingCount ?? 0, result?.WitnessCount ?? 0,
            result?.CitationCount ?? 0, result?.FlagCount ?? 0,
            result?.Loss ?? [], result?.Warnings ?? [],
            CanConfirm: errors.Count == 0 && result is not null,
            errors);
        lock (_gate)
            _staged[preview.PreviewId] = new Staged(preview, result);
        return preview;
    }

    /// <summary>Install a staged preview once.</summary>
    public VendorImportConfirmResult Confirm(
        string previewId, bool maskLiving = true)
    {
        Staged staged;
        lock (_gate)
        {
            if (!_staged.Remove(previewId, out staged!))
                throw new ArgumentException(
                    "Unknown or already-used vendor import preview; "
                    + "preview the file again.", nameof(previewId));
        }
        if (!staged.Preview.CanConfirm || staged.Result is null)
            throw new InvalidOperationException(
                "Preview has errors and cannot be confirmed: "
                + string.Join(" ", staged.Preview.Errors));
        var tree = staged.Result.ToRealTree(maskLiving);
        return new VendorImportConfirmResult(
            previewId, staged.Preview.Vendor, staged.Preview.FileName,
            tree, staged.Result.Loss,
            [
                $"Vendor-direct import ({staged.Preview.Vendor}); "
                + "GUIDs stable from vendor IDs. Witnesses/flags/"
                + "citations structured in vendor model, summarised "
                + "in person notes in tree view.",
                .. staged.Result.Warnings,
            ]);
    }

    public bool Cancel(string previewId)
    {
        lock (_gate) return _staged.Remove(previewId);
    }
}
