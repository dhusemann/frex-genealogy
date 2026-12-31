// Event location edit propagation + investigation guidance
// (2026-12-31): FTM-style edit-at-the-event, done safely. Editing a
// location on one event shows EVERY other event/location use that
// may need the same update — same place GUID, same typed string,
// same standardised resolution — plus near variants that might be
// the same place typed differently. Preview first; the researcher
// chooses per item, all, or none. Nothing propagates silently, and
// near variants are never pre-selected.
//
// Guidance warnings flag uses worth investigating before accepting:
// city/county far apart (opposite side of the state), several
// same-name cities in one state, county/state mismatch against the
// typed string, jurisdiction or name not existing at the event date,
// coordinates far from the place, address/place mismatch. Warnings
// advise; they never auto-repair (FREX 9.15, L-16..L-20).
namespace Genealogy.Graph.Places;

/// <summary>One event's use of a location: the occurrence being
/// edited or considered for propagation. TypedPlace is the string as
/// entered on that event; PlaceGuid its current standard record.</summary>
public sealed record EventPlaceUse(
    string Id, string PersonId, string Role,
    string? PersonName = null, int? Year = null,
    Guid? PlaceGuid = null, string? TypedPlace = null,
    string? OriginalWording = null, PlaceAddress? Address = null,
    double? Latitude = null, double? Longitude = null);

public enum PlaceWarningSeverity { Info, Investigate, Strong }

/// <summary>Investigation guidance for one use/place pairing.</summary>
public sealed record PlaceInvestigationWarning(
    string Code, PlaceWarningSeverity Severity, string Message,
    string Guidance, IReadOnlyList<Guid> RelatedPlaceGuids,
    double? DistanceKm = null);

public enum PropagationMatch
{
    Source,          // the event being edited; always updated
    SamePlaceGuid,   // exact: same standard record
    SameTypedString, // exact: identical typed location text
    SameResolution,  // exact: typed text standardises to same GUID
    NearVariant,     // same city name, different county/state/record
}

public sealed record PropagationItem(
    EventPlaceUse Use, PropagationMatch Match, string MatchReason,
    string Before, string After, bool DefaultSelected,
    IReadOnlyList<PlaceInvestigationWarning> Warnings);

public sealed record PropagationPreview(
    string SourceUseId, Place CorrectedPlace, bool IsFieldEdit,
    IReadOnlyList<PropagationItem> Items)
{
    public int ExactCount => Items.Count(i => i.Match is
        PropagationMatch.SamePlaceGuid or PropagationMatch.SameTypedString
        or PropagationMatch.SameResolution);
    public int VariantCount => Items.Count(i => i.Match == PropagationMatch.NearVariant);
    public int WarningCount => Items.Sum(i => i.Warnings.Count);
}

public enum PropagationSelection { All, None, PerItem }

public sealed record PropagationReport(
    IReadOnlyList<EventPlaceUse> UpdatedUses,
    IReadOnlyList<string> UpdatedUseIds,
    IReadOnlyList<string> HeldUseIds,
    Guid? LegacyPlaceGuid, string Summary);

public static class PlacePropagation
{
    // Thresholds (km): a city can sit far from its county seat, but
    // beyond these the pairing deserves a look before accepting.
    public const double CityCountyInvestigateKm = 80;
    public const double CityCountyStrongKm = 160;
    public const double CoordinatesFarKm = 25;
    public const double CoordinatesVeryFarKm = 100;

    /// <summary>Great-circle distance, km.</summary>
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        double dLat = (lat2 - lat1) * Math.PI / 180;
        double dLon = (lon2 - lon1) * Math.PI / 180;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180)
            * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Sqrt(a));
    }

    private static string Norm(string? s) =>
        s is null ? "" : PlaceDatabase.Normalize(
            string.Join(", ", s.Split(',').Select(p => Place.StripCounty(p.Trim()))));

    private static string[] TypedParts(string? typed) => typed is null ? []
        : typed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Investigation guidance for pairing a use with a place (the
    /// current record, or the proposed corrected record). Pure
    /// advice: every warning names what to check and why.
    /// </summary>
    public static IReadOnlyList<PlaceInvestigationWarning> Investigate(
        PlaceDatabase db, EventPlaceUse use, Place place)
    {
        var warnings = new List<PlaceInvestigationWarning>();
        var juris = place.JurisdictionAsOf(use.Year);
        var parts = TypedParts(use.TypedPlace ?? use.OriginalWording);

        // Several same-name cities in the same state: which one?
        var sameName = db.All.Where(p => p.Guid != place.Guid
            && PlaceDatabase.Normalize(p.Name) == PlaceDatabase.Normalize(place.Name)
            && p.Kind is PlaceKind.City or PlaceKind.Town or PlaceKind.Village)
            .ToList();
        var sameState = sameName.Where(p =>
            juris?.State is not null
            && string.Equals(p.JurisdictionAsOf(use.Year)?.State, juris.State,
                StringComparison.OrdinalIgnoreCase)).ToList();
        if (sameState.Count > 0)
            warnings.Add(new("same-name-cities-in-state",
                PlaceWarningSeverity.Investigate,
                $"{sameState.Count + 1} places named '{place.Name}' in {juris!.State}: "
                + string.Join("; ", sameState.Select(p => db.FormatFull(p.Guid, use.Year)))
                + $"; this event uses {db.FormatFull(place.Guid, use.Year)}",
                "Check the county on the source record against each candidate; "
                + "same-name towns in one state are a classic wrong-county trap.",
                sameState.Select(p => p.Guid).ToList()));

        // Typed county/state/country vs the record's chain.
        if (parts.Length >= 2 && juris?.County is not null
            && place.Kind is not (PlaceKind.County or PlaceKind.State or PlaceKind.Country))
        {
            var typedCounty = Norm(parts[1]);
            if (typedCounty.Length > 0
                && typedCounty != Norm(juris.County)
                && typedCounty != Norm(juris.State)
                && typedCounty != Norm(juris.Country))
                warnings.Add(new("county-mismatch", PlaceWarningSeverity.Strong,
                    $"Typed county '{parts[1]}' but record chain is "
                    + $"'{db.FormatFull(place.Guid, use.Year)}'",
                    "Either the typed county or the chosen record is wrong; "
                    + "check whether a same-name city exists in the typed county.",
                    sameName.Where(p => Norm(p.JurisdictionAsOf(use.Year)?.County) == typedCounty)
                        .Select(p => p.Guid).ToList()));
        }
        if (parts.Length >= 2 && juris?.State is not null
            && parts.Any(p => Norm(p).Length > 0
                && sameName.Any(c => Norm(c.JurisdictionAsOf(use.Year)?.State) == Norm(p)))
            && !parts.Any(p => Norm(p) == Norm(juris.State)))
            warnings.Add(new("state-mismatch", PlaceWarningSeverity.Investigate,
                $"Typed string names a state where another '{place.Name}' sits, "
                + $"but this record is in {juris.State}",
                "Confirm the state from the source before propagating this edit.",
                sameName.Select(p => p.Guid).ToList()));

        // City vs its county record: opposite side of the state?
        if (place.Latitude is { } plat && place.Longitude is { } plon
            && juris?.County is not null)
        {
            var county = (juris.CountyPlaceGuid is { } cg ? db.ByGuid(cg) : null)
                ?? db.All.FirstOrDefault(p => p.Kind == PlaceKind.County
                    && Norm(p.Name) == Norm(juris.County)
                    && string.Equals(p.JurisdictionAsOf(use.Year)?.State, juris.State,
                        StringComparison.OrdinalIgnoreCase));
            if (county is { Latitude: { } clat, Longitude: { } clon })
            {
                var km = DistanceKm(plat, plon, clat, clon);
                if (km >= CityCountyInvestigateKm)
                    warnings.Add(new("city-county-far-apart",
                        km >= CityCountyStrongKm
                            ? PlaceWarningSeverity.Strong
                            : PlaceWarningSeverity.Investigate,
                        $"'{place.Name}' is {km:F0} km from {county.Name} county record"
                        + (km >= CityCountyStrongKm
                            ? " — opposite side of the state territory" : ""),
                        "A city that far from its county seat usually means the "
                        + "wrong same-name city or the wrong county; verify both "
                        + "against the source and a map before accepting.",
                        [county.Guid], km));
            }
        }

        // Jurisdiction / name not existing at the event date.
        if (use.Year is { } year)
        {
            var periods = place.JurisdictionList
                .Where(j => j.FromYear is not null || j.ToYear is not null).ToList();
            if (periods.Count > 0 && periods.All(j => !j.ValidIn(year)))
                warnings.Add(new("jurisdiction-not-at-date",
                    PlaceWarningSeverity.Strong,
                    $"No jurisdiction period of '{place.Name}' covers {year} ("
                    + string.Join("; ", periods.Select(j =>
                        $"{j.County}, {j.State} {j.FromYear?.ToString() ?? "…"}–{j.ToYear?.ToString() ?? "…"}"))
                    + ")",
                    "The county/state chain shown may not have existed at the "
                    + "event date; check county formation/boundary changes and "
                    + "use the as-of chain for that year.",
                    []));
            else if (periods.Any(j => j.ValidIn(year) && j.FromYear is { } f && year - f <= 2))
                warnings.Add(new("jurisdiction-newly-formed",
                    PlaceWarningSeverity.Info,
                    $"Jurisdiction for '{place.Name}' was newly formed around {year}",
                    "Records near a county formation date may be filed under "
                    + "the parent county; search both.",
                    []));
            var namePeriods = place.Names
                .Where(n => n.FromYear is not null || n.ToYear is not null).ToList();
            if (namePeriods.Count > 0
                && !place.NameAsOf(year).Equals(place.Name, StringComparison.OrdinalIgnoreCase))
                warnings.Add(new("historical-name-at-date",
                    PlaceWarningSeverity.Info,
                    $"In {year} this place was '{place.NameAsOf(year)}', "
                    + $"not '{place.Name}'",
                    "Keep original wording as written; the standard record "
                    + "carries the historical name for that period.",
                    []));
        }

        // Event coordinates far from the place record.
        if (use.Latitude is { } ulat && use.Longitude is { } ulon
            && place.Latitude is { } plat2 && place.Longitude is { } plon2)
        {
            var km = DistanceKm(ulat, ulon, plat2, plon2);
            if (km >= CoordinatesFarKm)
                warnings.Add(new("coordinates-far",
                    km >= CoordinatesVeryFarKm
                        ? PlaceWarningSeverity.Strong
                        : PlaceWarningSeverity.Investigate,
                    $"Event coordinates are {km:F0} km from '{place.Name}' record",
                    "Either the pin or the place is wrong; check for a "
                    + "same-name place near the pin before propagating.",
                    sameName.Where(p => p.Latitude is not null)
                        .OrderBy(p => DistanceKm(ulat, ulon, p.Latitude!.Value, p.Longitude!.Value))
                        .Take(3).Select(p => p.Guid).ToList(), km));
        }

        // Address vs place mismatch: address original naming another
        // city/state than the chain, or address period vs event year.
        if (use.Address is { } addr)
        {
            if (addr.Original is { } orig && parts.Length == 0)
            {
                var oparts = TypedParts(orig);
                if (oparts.Length >= 2
                    && Norm(oparts[^2]).Length > 0
                    && juris?.State is not null
                    && Norm(oparts[^2]) != Norm(juris.State)
                    && Norm(oparts[^2]) != Norm(juris.Country))
                    warnings.Add(new("address-place-mismatch",
                        PlaceWarningSeverity.Investigate,
                        $"Address wording suggests '{oparts[^2]}' but place chain "
                        + $"is '{db.FormatFull(place.Guid, use.Year)}'",
                        "Address and place may belong to different events; "
                        + "verify which record the address came from. "
                        + "(Address text itself stays private.)",
                        []));
            }
            if (use.Year is { } ay
                && ((addr.FromYear is { } af && ay < af)
                    || (addr.ToYear is { } at && ay > at)))
                warnings.Add(new("address-period-mismatch",
                    PlaceWarningSeverity.Investigate,
                    $"Address period {addr.FromYear?.ToString() ?? "…"}–"
                    + $"{addr.ToYear?.ToString() ?? "…"} does not cover event year {ay}",
                    "The address may be from a different residence period; "
                    + "do not propagate it to this event without checking.",
                    []));
        }

        // Container outside its jurisdiction chain.
        var path = db.ContainerPath(place.Guid);
        if (path.Count > 0 && juris?.County is not null)
        {
            var rootJuris = path[0].JurisdictionAsOf(use.Year);
            if (rootJuris?.County is not null
                && Norm(rootJuris.County) != Norm(juris.County))
                warnings.Add(new("container-jurisdiction-mismatch",
                    PlaceWarningSeverity.Investigate,
                    $"Container '{path[0].Name}' chain county '{rootJuris.County}' "
                    + $"differs from place county '{juris.County}'",
                    "Check whether the container (cemetery/church/farm) is "
                    + "filed under the wrong county or the event place is.",
                    [path[0].Guid]));
        }
        return warnings;
    }

    /// <summary>
    /// Preview an edit made at one event. correctedPlace is either a
    /// different existing/new record (reassign) or an edited copy of
    /// the same GUID (field edit). Every matching use is listed with
    /// before/after and investigation warnings; exact matches default
    /// selected, near variants never do. Writes nothing.
    /// </summary>
    public static PropagationPreview Preview(
        PlaceDatabase db, IReadOnlyList<EventPlaceUse> uses,
        string sourceUseId, Place correctedPlace)
    {
        var source = uses.FirstOrDefault(u => u.Id == sourceUseId)
            ?? throw new ArgumentException($"source use '{sourceUseId}' not found");
        var isFieldEdit = source.PlaceGuid is { } sg && sg == correctedPlace.Guid;
        var sourceTyped = Norm(source.TypedPlace);
        var items = new List<PropagationItem>();

        string Before(EventPlaceUse u) => u.PlaceGuid is { } g && db.ByGuid(g) is not null
            ? db.FormatFull(g, u.Year)
            : u.TypedPlace ?? u.OriginalWording ?? "(no location)";
        string After(EventPlaceUse u)
        {
            // Format corrected record as of each event's year.
            var tmp = correctedPlace;
            var chain = tmp.Format(u.Year);
            return chain;
        }

        foreach (var use in uses)
        {
            PropagationMatch? match = null;
            var reason = "";
            if (use.Id == sourceUseId)
            { match = PropagationMatch.Source; reason = "event being edited"; }
            else if (source.PlaceGuid is { } spg && use.PlaceGuid == spg)
            { match = PropagationMatch.SamePlaceGuid; reason = "same place GUID"; }
            else if (sourceTyped.Length > 0 && Norm(use.TypedPlace) == sourceTyped)
            { match = PropagationMatch.SameTypedString; reason = "identical typed location"; }
            else if (use.TypedPlace is { } typed
                     && db.Standardize(typed, use.Year) is { } hit
                     && ((source.PlaceGuid is { } sp2 && hit.Place.Guid == sp2)
                         || hit.Place.Guid == correctedPlace.Guid)
                     // Guard: a typed county contradicting the resolved
                     // chain is a variant to investigate, never exact —
                     // standardise can pick a same-name city elsewhere.
                     && !(TypedParts(typed).Length >= 2
                          && hit.Place.JurisdictionAsOf(use.Year)?.County is { } hc
                          && Norm(TypedParts(typed)[1]).Length > 0
                          && Norm(TypedParts(typed)[1]) != Norm(hc)
                          && Norm(TypedParts(typed)[1])
                             != Norm(hit.Place.JurisdictionAsOf(use.Year)?.State)
                          && Norm(TypedParts(typed)[1])
                             != Norm(hit.Place.JurisdictionAsOf(use.Year)?.Country)))
            { match = PropagationMatch.SameResolution; reason = "typed location standardises to same place"; }
            else if (use.PlaceGuid is { } ug && db.ByGuid(ug) is { } other
                     && PlaceDatabase.Normalize(other.Name)
                        == PlaceDatabase.Normalize(correctedPlace.Name)
                     && other.Guid != correctedPlace.Guid)
            {
                match = PropagationMatch.NearVariant;
                reason = $"same name '{other.Name}', different record "
                    + $"({db.FormatFull(ug, use.Year)}) — investigate, not assumed same";
            }
            else if (use.TypedPlace is { } t2
                     && TypedParts(t2).FirstOrDefault() is { } city
                     && PlaceDatabase.Normalize(city)
                        == PlaceDatabase.Normalize(correctedPlace.Name)
                     && Norm(t2) != Norm(correctedPlace.Format(use.Year)))
            {
                match = PropagationMatch.NearVariant;
                reason = $"typed '{t2}' shares city name, chain differs — investigate";
            }
            if (match is null) continue;
            var warnings = Investigate(db, use, correctedPlace);
            items.Add(new PropagationItem(use, match.Value, reason,
                Before(use), After(use),
                match is PropagationMatch.Source or PropagationMatch.SamePlaceGuid
                    or PropagationMatch.SameTypedString
                    or PropagationMatch.SameResolution,
                warnings));
        }
        // Source first, exact matches, then variants; warnings float up.
        items = items
            .OrderBy(i => i.Match == PropagationMatch.Source ? 0
                : i.Match == PropagationMatch.NearVariant ? 2 : 1)
            .ThenByDescending(i => i.Warnings.Count)
            .ThenBy(i => i.Use.PersonName ?? i.Use.PersonId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new PropagationPreview(sourceUseId, correctedPlace, isFieldEdit, items);
    }

    /// <summary>
    /// Apply a previewed edit with the researcher's selection: all
    /// exact matches, none (source only), or per-item ids. Near
    /// variants update only when explicitly named in per-item ids
    /// (All means all EXACT matches). Field edit of a shared record:
    /// declined exact uses are pinned to a legacy copy preserving the
    /// old values, so declining really declines. Original wording on
    /// every use is preserved untouched.
    /// </summary>
    public static PropagationReport Apply(
        PlaceDatabase db, IReadOnlyList<EventPlaceUse> uses,
        PropagationPreview preview, PropagationSelection selection,
        IReadOnlyCollection<string>? selectedUseIds = null)
    {
        var selected = new HashSet<string> { preview.SourceUseId };
        foreach (var item in preview.Items)
        {
            if (item.Match == PropagationMatch.Source) continue;
            var take = selection switch
            {
                PropagationSelection.All => item.Match != PropagationMatch.NearVariant,
                PropagationSelection.None => false,
                _ => selectedUseIds?.Contains(item.Use.Id) == true,
            };
            if (take) selected.Add(item.Use.Id);
        }

        // Commit corrected record: replace same GUID, add if new.
        var corrected = preview.CorrectedPlace;
        Guid? legacyGuid = null;
        if (preview.IsFieldEdit)
        {
            var declinedExact = preview.Items.Any(i =>
                i.Match != PropagationMatch.NearVariant
                && i.Match != PropagationMatch.Source
                && !selected.Contains(i.Use.Id));
            if (declinedExact && db.ByGuid(corrected.Guid) is { } old)
            {
                var legacy = old with
                {
                    Guid = Guid.NewGuid(),
                    Note = ((old.Note ?? "") + $" Legacy copy split {DateTime.UtcNow:yyyy-MM-dd} "
                        + "when an event location edit was declined for some events.").Trim(),
                };
                db.Replace(legacy);
                legacyGuid = legacy.Guid;
            }
            db.Replace(corrected);
        }
        else if (db.ByGuid(corrected.Guid) is null)
            db.Replace(corrected);

        var updated = new List<EventPlaceUse>();
        var updatedIds = new List<string>();
        var heldIds = new List<string>();
        foreach (var use in uses)
        {
            var item = preview.Items.FirstOrDefault(i => i.Use.Id == use.Id);
            if (item is null) { updated.Add(use); continue; }
            if (selected.Contains(use.Id))
            {
                updated.Add(use with { PlaceGuid = corrected.Guid });
                updatedIds.Add(use.Id);
            }
            else
            {
                heldIds.Add(use.Id);
                updated.Add(legacyGuid is { } lg
                    && item.Match != PropagationMatch.NearVariant
                    ? use with { PlaceGuid = lg }
                    : use);
            }
        }
        var summary = $"updated {updatedIds.Count} event(s) "
            + $"(source + {updatedIds.Count - 1} propagated), held {heldIds.Count}"
            + (legacyGuid is not null
                ? $"; declined events pinned to legacy place {legacyGuid}" : "")
            + $"; {preview.VariantCount} near variant(s) listed for investigation";
        return new PropagationReport(updated, updatedIds, heldIds, legacyGuid, summary);
    }
}
