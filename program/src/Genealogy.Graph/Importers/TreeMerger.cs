// Full tree + small subsets (project author, 2026-12-28): Ancestry export is
// full-tree only; FTM can export small sets. A subset overlays the full
// tree: merge/dedupe by stable IDs/GUIDs (_UID/UID/_APID/DNA Markers),
// NEVER by name alone. Xrefs match only when caller asserts same source
// (xrefs collide across exports). Conflicts keep base values and report.
namespace Genealogy.Graph.Importers;

public sealed record TreeMergeReport(
    int MatchedPeople,
    int AddedPeople,
    int MatchedFamilies,
    int AddedFamilies,
    IReadOnlyList<string> Conflicts,
    IReadOnlyList<string> Notes);

public static class TreeMerger
{
    /// <summary>Overlay a subset (e.g. FTM small set) onto a full tree
    /// (e.g. Ancestry full export). Overlay fills blanks and unions
    /// events/notes/tags/GUIDs on matched people; unmatched overlay
    /// people are added under prefixed xrefs so nothing collides.</summary>
    public static (RealTreeLoadResult Merged, TreeMergeReport Report) Overlay(
        RealTreeLoadResult baseTree, RealTreeLoadResult overlay,
        bool sameSourceXrefs = false, string overlayPrefix = "subset")
    {
        var conflicts = new List<string>();
        var notes = new List<string>();
        var people = baseTree.People.ToList();
        var byIdentity = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < people.Count; i++)
            foreach (var key in people[i].IdentityKeys)
                byIdentity.TryAdd(key, i);
        var byXref = people.Select((p, i) => (p.XrefId, i))
            .ToDictionary(x => x.XrefId, x => x.i, StringComparer.OrdinalIgnoreCase);

        var xrefMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var matched = 0;
        var added = 0;
        foreach (var incoming in overlay.People)
        {
            int? index = null;
            foreach (var key in incoming.IdentityKeys)
                if (byIdentity.TryGetValue(key, out var found)) { index = found; break; }
            if (index is null && sameSourceXrefs
                && byXref.TryGetValue(incoming.XrefId, out var byX))
                index = byX;

            if (index is { } i)
            {
                matched++;
                xrefMap[incoming.XrefId] = people[i].XrefId;
                people[i] = MergePerson(people[i], incoming, conflicts);
            }
            else
            {
                added++;
                var newXref = $"@{overlayPrefix}:{incoming.XrefId.Trim('@')}@";
                xrefMap[incoming.XrefId] = newXref;
                people.Add(incoming with { XrefId = newXref });
                if (incoming.IdentityKeys.Count == 0)
                    notes.Add(
                        $"'{incoming.Name}' added unmatched: no stable ID/GUID, " +
                        "and name alone never merges.");
            }
        }

        string? Map(string? xref) =>
            xref is null ? null
            : xrefMap.TryGetValue(xref, out var mapped) ? mapped
            : sameSourceXrefs ? xref : null;

        var families = baseTree.Families.ToList();
        var familyKeys = families.Select(FamilyKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matchedFamilies = 0;
        var addedFamilies = 0;
        foreach (var family in overlay.Families)
        {
            var remapped = family with
            {
                HusbandXref = Map(family.HusbandXref),
                WifeXref = Map(family.WifeXref),
                ChildXrefs = family.ChildXrefs.Select(c => Map(c))
                    .Where(c => c is not null).Cast<string>().ToList(),
            };
            if (remapped.HusbandXref is null && remapped.WifeXref is null
                && remapped.ChildXrefs.Count == 0)
            {
                notes.Add($"Overlay family {family.XrefId} skipped: no members mapped.");
                continue;
            }
            if (!familyKeys.Add(FamilyKey(remapped)))
            {
                matchedFamilies++;
                continue;
            }
            addedFamilies++;
            families.Add(remapped with
            {
                XrefId = $"@{overlayPrefix}:{family.XrefId.Trim('@')}@",
            });
        }

        var merged = baseTree with
        {
            People = people,
            Families = families,
            SourceName = $"{baseTree.SourceName} + overlay {overlay.SourceName}",
            Warnings = [.. baseTree.Warnings, .. overlay.Warnings,
                $"Overlay merge: {matched} matched, {added} added people; " +
                $"{matchedFamilies} matched, {addedFamilies} added families."],
        };
        return (merged, new TreeMergeReport(matched, added, matchedFamilies,
            addedFamilies, conflicts, notes));
    }

    private static string FamilyKey(RealTreeFamily family) =>
        $"{family.HusbandXref}|{family.WifeXref}|" +
        string.Join(",", family.ChildXrefs.OrderBy(c => c, StringComparer.OrdinalIgnoreCase));

    private static RealTreePerson MergePerson(RealTreePerson basePerson,
        RealTreePerson incoming, List<string> conflicts)
    {
        string? Fill(string? baseValue, string? incomingValue, string field)
        {
            if (string.IsNullOrWhiteSpace(baseValue)) return incomingValue;
            if (!string.IsNullOrWhiteSpace(incomingValue)
                && !string.Equals(baseValue, incomingValue, StringComparison.OrdinalIgnoreCase))
                conflicts.Add(
                    $"{basePerson.Name}: {field} conflict base '{baseValue}' vs " +
                    $"overlay '{incomingValue}' — base kept, review manually.");
            return baseValue;
        }
        return basePerson with
        {
            Sex = Fill(basePerson.Sex, incoming.Sex, "sex"),
            BirthDate = Fill(basePerson.BirthDate, incoming.BirthDate, "birth date"),
            BirthPlace = Fill(basePerson.BirthPlace, incoming.BirthPlace, "birth place"),
            DeathDate = Fill(basePerson.DeathDate, incoming.DeathDate, "death date"),
            IsLiving = basePerson.IsLiving && incoming.IsLiving,
            Events = basePerson.Events.Concat(incoming.Events)
                .DistinctBy(e => $"{e.Tag}|{e.Date}|{e.Place}|{e.Value}").ToList(),
            Notes = basePerson.Notes.Concat(incoming.Notes)
                .Distinct(StringComparer.Ordinal).ToList(),
            DnaMarkerGuids = basePerson.DnaMarkerGuids.Concat(incoming.DnaMarkerGuids)
                .Distinct().ToList(),
            IdentityKeys = basePerson.IdentityKeys.Concat(incoming.IdentityKeys)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Status = basePerson.Status.Picture != Dna.KitManagement.PictureStatus.Unknown
                ? basePerson.Status : incoming.Status,
        };
    }
}
