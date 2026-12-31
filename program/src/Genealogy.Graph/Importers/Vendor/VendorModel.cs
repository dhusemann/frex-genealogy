// Direct vendor-file readers (2026-12-30, Project author: "if we had tmg
// data exchange format working directly with vendor files would be
// much beta [better] for data exchange" + "family historian also"
// + "it also exports native gedcom 7" + "build it").
//
// Vendor-direct is the preferred exchange path: TMG project DBFs,
// RootsMagic SQLite, Family Historian project/GEDCOM 7, FTM SQLite
// — read in place, read-only, never written. GEDCOM export/import
// is the fallback when a vendor file is unavailable or opaque.
// Every reader produces this common model with stable GUIDs
// derived from vendor IDs (same file -> same GUIDs on re-import),
// a loss report for anything that could not map (never silent),
// and living masking applied on projection to the tree view.
using System.Security.Cryptography;
using System.Text;

namespace Genealogy.Graph.Importers.Vendor;

public enum VendorKind
{
    Tmg,
    RootsMagic,
    FamilyHistorian,
    FamilyTreeMaker,
}

/// <summary>Stable GUIDs from vendor identity: SHA-256 of
/// "vendor:kind:vendorId", shaped as a version-5-style UUID.
/// Same vendor record re-imported keeps its GUID; a vendor ID
/// change is a new identity and is reported, not merged by name.</summary>
public static class VendorGuid
{
    public static Guid For(VendorKind vendor, string kind, string vendorId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{vendor}:{kind}:{vendorId}"));
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50); // version 5 style
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC variant
        return new Guid(bytes);
    }
}

public sealed record VendorName(
    string Value, string? Type = null, bool IsPrimary = false);

public sealed record VendorWitness(
    Guid? PersonId, string? VendorPersonId, string Role);

public sealed record VendorCitation(
    Guid Id, string? SourceTitle, string? Detail,
    string? VendorId = null);

public sealed record VendorEvent(
    Guid Id,
    string Type,
    string? Date,
    string? Place,
    string? Value,
    Guid? PrincipalPersonId,
    Guid? FamilyId,
    IReadOnlyList<VendorWitness> Witnesses,
    IReadOnlyList<VendorCitation> Citations,
    string? VendorId = null);

public sealed record VendorPerson(
    Guid Id,
    string VendorId,
    IReadOnlyList<VendorName> Names,
    string? Sex,
    bool IsLiving,
    IReadOnlyDictionary<string, string> Flags,
    IReadOnlyList<string> Notes)
{
    public string DisplayName =>
        Names.FirstOrDefault(n => n.IsPrimary)?.Value
        ?? Names.FirstOrDefault()?.Value
        ?? $"Vendor person {VendorId}";
}

public sealed record VendorFamily(
    Guid Id,
    string VendorId,
    Guid? Partner1Id,
    Guid? Partner2Id,
    IReadOnlyList<Guid> ChildIds);

public sealed record VendorPlace(
    Guid Id, string VendorId, string Name);

/// <summary>Something a reader saw but could not map. Loss is
/// reported with counts, never silent (FREX rule).</summary>
public sealed record VendorLossEntry(
    string Category, long Count, string Detail);

public sealed record VendorImportResult(
    VendorKind Vendor,
    string SourceName,
    IReadOnlyList<VendorPerson> People,
    IReadOnlyList<VendorFamily> Families,
    IReadOnlyList<VendorEvent> Events,
    IReadOnlyList<VendorPlace> Places,
    IReadOnlyList<VendorLossEntry> Loss,
    IReadOnlyList<string> Warnings)
{
    public int LivingCount => People.Count(p => p.IsLiving);
    public int WitnessCount => Events.Sum(e => e.Witnesses.Count);
    public int CitationCount => Events.Sum(e => e.Citations.Count);
    public int FlagCount => People.Sum(p => p.Flags.Count);

    /// <summary>Project into the tree view model. Witnesses, flags
    /// and citations ride in notes (the full vendor model keeps
    /// them structured); living masked when requested.</summary>
    public RealTreeLoadResult ToRealTree(bool maskLiving = true)
    {
        var xrefByGuid = People.ToDictionary(
            p => p.Id, p => $"@{Vendor}:{p.VendorId}@");
        string? Xref(Guid? id) =>
            id is { } g && xrefByGuid.TryGetValue(g, out var x) ? x : null;
        var people = People.Select(p =>
        {
            var events = Events
                .Where(e => e.PrincipalPersonId == p.Id)
                .Select(e => new RealTreeEvent(
                    e.Type, e.Date, e.Place, e.Value)).ToList();
            var birth = events.FirstOrDefault(e =>
                e.Tag is "BIRT" or "Birth");
            var death = events.FirstOrDefault(e =>
                e.Tag is "DEAT" or "Death");
            var notes = new List<string>(p.Notes);
            if (p.Flags.Count > 0)
                notes.Add("Flags: " + string.Join(", ",
                    p.Flags.Select(f => $"{f.Key}={f.Value}")));
            foreach (var e in Events.Where(
                         e => e.PrincipalPersonId == p.Id))
            {
                foreach (var w in e.Witnesses)
                    notes.Add($"Witness on {e.Type}: "
                        + $"{w.VendorPersonId ?? w.PersonId?.ToString()}"
                        + $" ({w.Role})");
                foreach (var c in e.Citations)
                    notes.Add($"Citation on {e.Type}: "
                        + $"{c.SourceTitle} {c.Detail}".Trim());
            }
            var person = new RealTreePerson(
                xrefByGuid[p.Id], p.DisplayName, p.Sex,
                birth?.Date, birth?.Place, death?.Date, p.IsLiving,
                events, notes, [],
                TagsPictureInterpreter.Interpret(p.DisplayName, null, null),
                [$"VENDOR:{Vendor}:{p.VendorId}", $"GUID:{p.Id:D}"]);
            return maskLiving && p.IsLiving
                ? person with
                {
                    Name = "Living",
                    BirthDate = null, BirthPlace = null,
                    DeathDate = null, Events = [], Notes = [],
                    Status = person.Status with { PersonLabel = "Living" },
                }
                : person;
        }).ToList();
        var families = Families.Select(f => new RealTreeFamily(
            $"@{Vendor}F:{f.VendorId}@",
            Xref(f.Partner1Id), Xref(f.Partner2Id),
            f.ChildIds.Select(id => Xref(id) ?? "")
                .Where(x => x.Length > 0).ToList(),
            Events.Where(e => e.FamilyId == f.Id)
                .Select(e => new RealTreeEvent(
                    e.Type, e.Date, e.Place, e.Value)).ToList()))
            .ToList();
        var warnings = Warnings.Concat(Loss.Select(l =>
            $"Loss [{l.Category}] x{l.Count}: {l.Detail}")).ToList();
        return new RealTreeLoadResult(
            SourceName, IsSample: false, people, families, warnings,
            new ImportProvenance(
                $"vendor-direct-{Vendor}", SourceName,
                ImportedUtc: DateTimeOffset.UtcNow));
    }
}

/// <summary>Shared helpers for vendor readers.</summary>
public static class VendorReaderCommon
{
    /// <summary>Living heuristic shared with the GEDCOM loader:
    /// no death event and birth year missing or >= cutoff.</summary>
    public static bool LooksLiving(
        string? birthDate, string? deathDate, int cutoffYear = 1925)
    {
        if (!string.IsNullOrWhiteSpace(deathDate)) return false;
        var year = ExtractYear(birthDate);
        return year is null || year >= cutoffYear;
    }

    public static int? ExtractYear(string? date)
    {
        if (string.IsNullOrWhiteSpace(date)) return null;
        for (var i = 0; i + 4 <= date.Length; i++)
        {
            if (char.IsDigit(date[i]) && char.IsDigit(date[i + 1])
                && char.IsDigit(date[i + 2]) && char.IsDigit(date[i + 3])
                && int.TryParse(date.AsSpan(i, 4), out var year)
                && year is >= 1000 and <= 2100)
                return year;
        }
        return null;
    }

    /// <summary>First non-empty value among alias column names
    /// (case-insensitive) in a vendor row.</summary>
    public static string? Pick(
        IReadOnlyDictionary<string, string?> row, params string[] aliases)
    {
        foreach (var alias in aliases)
        {
            foreach (var (key, value) in row)
            {
                if (key.Equals(alias, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }
        }
        return null;
    }

    public static bool HasAnyColumn(
        IEnumerable<string> columns, params string[] aliases) =>
        columns.Any(c => aliases.Contains(c,
            StringComparer.OrdinalIgnoreCase));
}
