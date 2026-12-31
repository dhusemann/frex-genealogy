// Manual data entry (2026-12-31): create the first person by hand
// (name, dates, places), add that person's kit data, and record
// which kits a person has access to / manages — controlled, notes
// only, or view only. Access is not ownership: a person may manage
// kits owned by others, and the record says so. Kit import offers
// the accessible kits and prompts per kit at preview (see
// AncestryMultiKitImportService prompts); nothing imports a kit the
// accessor did not choose. Typed dates/places are preserved verbatim;
// standardisation is an added resolution, never a rewrite.
using System.Globalization;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Graph.Places;

namespace Genealogy.Graph.Importers;

public sealed record ManualPersonInput(
    string GivenName,
    string? Surname = null,
    string? Sex = null,
    string? BirthDate = null,
    string? BirthPlace = null,
    Guid? BirthPlaceGuid = null,
    string? DeathDate = null,
    string? DeathPlace = null,
    Guid? DeathPlaceGuid = null,
    bool? Living = null,
    string? Notes = null,
    string? Source = null);

public sealed record ManualPersonRecord(
    Guid PersonId, string XrefId, string GivenName, string? Surname,
    string DisplayName, string? Sex,
    string? BirthDate, string? BirthPlace, Guid? BirthPlaceGuid,
    string? BirthPlaceStandardized,
    string? DeathDate, string? DeathPlace, Guid? DeathPlaceGuid,
    string? DeathPlaceStandardized,
    bool IsLiving, bool IsFirstPerson,
    string? Notes, string? Source, DateTimeOffset CreatedUtc)
{
    /// <summary>Tree-shaped view so manual people sit beside imported
    /// tree people without a second person model.</summary>
    public RealTreePerson ToRealTreePerson() => new(
        XrefId, DisplayName, Sex, BirthDate,
        BirthPlaceStandardized ?? BirthPlace, DeathDate, IsLiving,
        Events:
        [
            .. BirthDate is null && BirthPlace is null
                ? Array.Empty<RealTreeEvent>()
                : [new RealTreeEvent("BIRT", BirthDate,
                    BirthPlaceStandardized ?? BirthPlace, null)],
            .. DeathDate is null && DeathPlace is null
                ? Array.Empty<RealTreeEvent>()
                : [new RealTreeEvent("DEAT", DeathDate,
                    DeathPlaceStandardized ?? DeathPlace, null)],
        ],
        Notes: Notes is null ? [] : [Notes],
        DnaMarkerGuids: [],
        Status: new WorkedPersonStatus(DisplayName, PictureStatus.Unknown,
            WorkedRole.Unknown, [], [], false, null),
        IdentityKeys: [$"manual:{PersonId:D}"]);
}

/// <summary>Kit data added for a person (their own tested kit).</summary>
public sealed record ManualKitInput(
    Guid KitId, string KitName,
    DnaService Service = DnaService.Ancestry,
    KitControl Control = KitControl.Controlled,
    bool MakePrimary = false,
    string? Note = null);

/// <summary>A person has access to / manages a kit at a level.
/// Accessor is not thereby the owner; OwnerPersonId says whose kit
/// it is when known.</summary>
public sealed record KitAccessRecord(
    Guid AccessorPersonId, Guid KitId, string KitName,
    DnaService Service, Guid? OwnerPersonId, string? OwnerName,
    KitPermission Access, string GrantedBy, string Note,
    DateTimeOffset GrantedUtc, DateTimeOffset? LastImportUtc = null);

public sealed record ManualPersonResult(
    ManualPersonRecord Person, IReadOnlyList<string> Warnings);

/// <summary>
/// Manual entry registry: people created by hand, their kits, and
/// kit-access records. Wraps KitManager so owner/manager/permission
/// rules stay in one place. Persistence via snapshot callbacks
/// (FrexStore manual_people + kit_access tables).
/// </summary>
public sealed class ManualPersonEntryService
{
    private readonly KitManager _kits;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Dictionary<Guid, ManualPersonRecord> _people = [];
    private readonly Dictionary<(Guid, Guid), KitAccessRecord> _access = [];
    private int _xrefCounter;

    public ManualPersonEntryService(
        KitManager kits, Func<DateTimeOffset>? clock = null)
    {
        _kits = kits;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public IReadOnlyCollection<ManualPersonRecord> People => _people.Values;
    public IReadOnlyCollection<KitAccessRecord> AccessRecords => _access.Values;
    public ManualPersonRecord? Person(Guid personId) =>
        _people.TryGetValue(personId, out var p) ? p : null;
    public ManualPersonRecord? FirstPerson =>
        _people.Values.FirstOrDefault(p => p.IsFirstPerson);

    /// <summary>Called after any change (persistence hook).</summary>
    public Action<IReadOnlyList<ManualPersonRecord>,
        IReadOnlyList<KitAccessRecord>>? OnChanged { get; set; }

    /// <summary>Create a person manually. First person created is the
    /// index/first person. Dates validated when parseable; typed
    /// wording preserved; places standardised when a place database
    /// is supplied and a match is found (GUID recorded).</summary>
    public ManualPersonResult CreatePerson(
        ManualPersonInput input, PlaceDatabase? places = null,
        Guid? personId = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.GivenName)
            && string.IsNullOrWhiteSpace(input.Surname))
            throw new ArgumentException(
                "A name is required (given name and/or surname).", nameof(input));
        var warnings = new List<string>();
        var birthYear = YearOf(input.BirthDate, "birth", warnings);
        var deathYear = YearOf(input.DeathDate, "death", warnings);
        if (birthYear is { } b && deathYear is { } d && d < b)
            throw new ArgumentException(
                $"Death year {d} is before birth year {b}; fix the dates.",
                nameof(input));
        var living = input.Living ?? deathYear is null;
        if (living && deathYear is not null)
            throw new ArgumentException(
                "Person is marked living but has a death date; fix one.",
                nameof(input));
        if (!living && deathYear is null)
            warnings.Add("Marked not living with no death date recorded.");

        (Guid?, string?) Resolve(string? typed, Guid? supplied, string label)
        {
            if (supplied is { } guid)
                return (guid, places?.ByGuid(guid)?.Format());
            if (typed is { Length: > 0 } && places?.Standardize(typed) is { } hit)
                return (hit.Place.Guid, hit.Standardized);
            if (typed is { Length: > 0 })
                warnings.Add($"{label} place '{typed}' kept verbatim; " +
                             "no standard place matched yet.");
            return (null, null);
        }
        var (birthGuid, birthStd) = Resolve(
            input.BirthPlace, input.BirthPlaceGuid, "Birth");
        var (deathGuid, deathStd) = Resolve(
            input.DeathPlace, input.DeathPlaceGuid, "Death");

        var display = string.Join(" ", new[]
            { input.GivenName.Trim(), input.Surname?.Trim() }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        var record = new ManualPersonRecord(
            personId ?? Guid.NewGuid(),
            $"MANUAL-{++_xrefCounter:D4}",
            input.GivenName.Trim(), NullIfEmpty(input.Surname), display,
            NullIfEmpty(input.Sex),
            NullIfEmpty(input.BirthDate), NullIfEmpty(input.BirthPlace),
            birthGuid, birthStd,
            NullIfEmpty(input.DeathDate), NullIfEmpty(input.DeathPlace),
            deathGuid, deathStd,
            living, IsFirstPerson: _people.Count == 0,
            NullIfEmpty(input.Notes), NullIfEmpty(input.Source), _clock());
        if (_people.ContainsKey(record.PersonId))
            throw new ArgumentException(
                $"Person {record.PersonId:D} already exists.", nameof(personId));
        _people[record.PersonId] = record;
        Changed();
        return new ManualPersonResult(record, warnings);
    }

    /// <summary>Add kit data for a person: registers the tested kit,
    /// links it to the person as owner (explicit assertion), records
    /// the person's own access to it, optionally primary.</summary>
    public KitAccessRecord AddKitForPerson(
        Guid personId, ManualKitInput input, string actor = "manual entry")
    {
        var person = RequirePerson(personId);
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.KitName))
            throw new ArgumentException("Kit name is required.", nameof(input));
        var currentOwner = _kits.MultiKit.PersonOfKit(input.KitId);
        if (currentOwner is not null && currentOwner.PersonId != personId)
            throw new InvalidOperationException(
                $"Kit {input.KitId:D} already belongs to " +
                $"'{currentOwner.DisplayName}'; it cannot be added to " +
                $"'{person.DisplayName}' (name is not identity).");
        _kits.RegisterKit(new KitObservation(
            input.KitId, input.KitName, input.Service, IsHomeKit: true),
            input.Control, actor);
        if (currentOwner is null)
        {
            if (_kits.MultiKit.Person(personId) is null)
                _kits.MultiKit.CreatePerson(person.DisplayName, input.KitId,
                    input.Note ?? "Manual entry: kit added for this person.",
                    personId);
            else
                _kits.LinkOwner(personId, input.KitId,
                    input.Note ?? "Manual entry: kit added for this person.",
                    actor);
        }
        if (input.MakePrimary) _kits.SetPrimaryKit(personId, input.KitId, actor);
        var access = RecordAccess(personId, input.KitId, input.KitName,
            input.Service, personId, person.DisplayName,
            input.Control == KitControl.Controlled
                ? KitPermission.Controlled : KitPermission.NotesOnly,
            actor, input.Note ?? "Own kit, added by manual entry.");
        Changed();
        return access;
    }

    /// <summary>Record that a person has access to / manages a kit
    /// (their own or someone else's) at controlled/notes/view level.
    /// When the owner is known, the accessor is also registered as a
    /// support manager at that permission — manager, not owner.</summary>
    public KitAccessRecord RecordKitAccess(
        Guid accessorPersonId, Guid kitId, string kitName,
        DnaService service, KitPermission access,
        Guid? ownerPersonId = null, string? ownerName = null,
        string grantedBy = "manual entry", string? note = null)
    {
        var accessor = RequirePerson(accessorPersonId);
        if (string.IsNullOrWhiteSpace(kitName))
            throw new ArgumentException("Kit name is required.", nameof(kitName));
        _kits.RegisterKit(new KitObservation(kitId, kitName, service),
            access == KitPermission.Controlled
                ? KitControl.Controlled : KitControl.MatchOnly, grantedBy);
        var record = RecordAccess(accessorPersonId, kitId, kitName, service,
            ownerPersonId, ownerName, access, grantedBy,
            note ?? $"{accessor.DisplayName} has {access} access to this kit.");
        // Mirror into manager assignments when the owner person exists
        // in the registry and the kit is linked to them.
        if (ownerPersonId is { } owner
            && _kits.MultiKit.PersonOfKit(kitId)?.PersonId == owner)
        {
            var manager = _kits.Managers.FirstOrDefault(m =>
                    m.ManagerPersonId == accessorPersonId)
                ?? _kits.RegisterManager(accessor.DisplayName,
                    accessorPersonId, actor: grantedBy);
            _kits.AssignSupport(manager.ManagerId, owner, access, grantedBy,
                record.Note, kitId);
        }
        Changed();
        return record;
    }

    public IReadOnlyList<KitAccessRecord> AccessibleKits(Guid personId) =>
        _access.Values.Where(a => a.AccessorPersonId == personId)
            .OrderBy(a => a.KitName, StringComparer.OrdinalIgnoreCase).ToList();

    public void MarkImported(Guid accessorPersonId, Guid kitId)
    {
        if (_access.TryGetValue((accessorPersonId, kitId), out var record))
        {
            _access[(accessorPersonId, kitId)] =
                record with { LastImportUtc = _clock() };
            Changed();
        }
    }

    public (IReadOnlyList<ManualPersonRecord> People,
        IReadOnlyList<KitAccessRecord> Access) Snapshot() =>
        (_people.Values.ToList(), _access.Values.ToList());

    public void Restore(
        IEnumerable<ManualPersonRecord> people,
        IEnumerable<KitAccessRecord> access)
    {
        _people.Clear(); _access.Clear();
        foreach (var p in people)
        {
            _people[p.PersonId] = p;
            if (p.XrefId.StartsWith("MANUAL-", StringComparison.Ordinal)
                && int.TryParse(p.XrefId[7..], out var n))
                _xrefCounter = Math.Max(_xrefCounter, n);
        }
        foreach (var a in access)
            _access[(a.AccessorPersonId, a.KitId)] = a;
    }

    private KitAccessRecord RecordAccess(
        Guid accessorPersonId, Guid kitId, string kitName,
        DnaService service, Guid? ownerPersonId, string? ownerName,
        KitPermission access, string grantedBy, string note)
    {
        var record = new KitAccessRecord(
            accessorPersonId, kitId, kitName, service,
            ownerPersonId, ownerName, access, grantedBy, note, _clock(),
            _access.TryGetValue((accessorPersonId, kitId), out var prior)
                ? prior.LastImportUtc : null);
        _access[(accessorPersonId, kitId)] = record;
        return record;
    }

    private ManualPersonRecord RequirePerson(Guid personId) =>
        Person(personId) ?? throw new ArgumentException(
            $"Person {personId:D} was not created by manual entry.",
            nameof(personId));

    private void Changed() =>
        OnChanged?.Invoke(_people.Values.ToList(), _access.Values.ToList());

    private static string? NullIfEmpty(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static int? YearOf(string? date, string label, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(date)) return null;
        var text = date.Trim();
        foreach (var format in new[]
                 { "yyyy-MM-dd", "d MMM yyyy", "dd MMM yyyy", "MMM d, yyyy", "yyyy" })
            if (DateTime.TryParseExact(text, format,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return parsed.Year;
        var digits = new string(text.Where(char.IsDigit).ToArray());
        for (var i = 0; i + 4 <= digits.Length; i++)
            if (int.TryParse(digits.AsSpan(i, 4), out var year)
                && year is >= 1000 and <= 2100)
            {
                warnings.Add($"{label} date '{text}' kept verbatim; " +
                             $"year read as {year}.");
                return year;
            }
        warnings.Add($"{label} date '{text}' kept verbatim; no year recognised.");
        return null;
    }
}
