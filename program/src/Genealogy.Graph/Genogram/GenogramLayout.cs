namespace Genealogy.Graph.Genogram;

public sealed record GenogramPosition(Guid PersonId, int Generation, double X, double Y);

public sealed record GenogramLayoutResult(
    Guid FocusId,
    IReadOnlyDictionary<Guid, GenogramPosition> Placements,
    double Width,
    double Height)
{
    public GenogramPosition? Of(Guid id) =>
        Placements.TryGetValue(id, out var p) ? p : null;
}

/// <summary>
/// Three-generation genogram layout: parents above, focus generation in
/// the middle (partners side by side, siblings included), children below.
/// Generation is assigned by walking unions (same generation), parent
/// links (-1) and child links (+1) from the focus person, then clipped
/// to the requested generations up/down. Within a generation, partners
/// are kept adjacent and children are ordered under their parents by
/// barycentre iterations. Deterministic for the same document.
/// </summary>
public static class GenogramLayout
{
    public const double ColumnWidth = 150;
    public const double RowHeight = 190;
    public const double Margin = 90;

    public static GenogramLayoutResult Layout(
        GenogramDocument doc, Guid focusId, GenogramOptions? options = null)
    {
        options ??= GenogramOptions.ThreeGeneration;
        if (doc.Person(focusId) is null)
            throw new ArgumentException($"Focus person {focusId} is not in the genogram.");

        var generation = new Dictionary<Guid, int> { [focusId] = 0 };
        var queue = new Queue<Guid>([focusId]);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            var g = generation[id];
            void Visit(Guid other, int gen)
            {
                if (!generation.ContainsKey(other))
                {
                    generation[other] = gen;
                    queue.Enqueue(other);
                }
            }
            foreach (var u in doc.Unions)
            {
                if (u.PartnerA == id) Visit(u.PartnerB, g);
                if (u.PartnerB == id) Visit(u.PartnerA, g);
            }
            foreach (var l in doc.ParentLinks)
            {
                if (l.ChildId == id) Visit(l.ParentId, g - 1);
                if (l.ParentId == id) Visit(l.ChildId, g + 1);
            }
        }

        var included = generation
            .Where(kv => kv.Value >= -options.GenerationsUp
                         && kv.Value <= options.GenerationsDown)
            .ToDictionary(kv => kv.Key, kv => kv.Value);
        // Siblings of focus/children share parents: pull in anyone whose
        // parent is included one generation up, within range.
        foreach (var l in doc.ParentLinks)
            if (included.TryGetValue(l.ParentId, out var pg)
                && pg + 1 <= options.GenerationsDown
                && !included.ContainsKey(l.ChildId))
                included[l.ChildId] = pg + 1;

        var byGen = included.GroupBy(kv => kv.Value)
            .ToDictionary(g => g.Key, g => g.Select(kv => kv.Key).ToList());

        // Initial order: focus first in its generation, then birth year/name.
        foreach (var gen in byGen.Keys.ToList())
            byGen[gen] = byGen[gen]
                .OrderBy(id => id == focusId ? 0 : 1)
                .ThenBy(id => doc.Person(id)?.BirthYear ?? int.MaxValue)
                .ThenBy(id => doc.Person(id)?.Name ?? "", StringComparer.Ordinal)
                .ToList();

        // Barycentre passes + partner adjacency.
        var xIndex = byGen.ToDictionary(
            g => g.Key,
            g => g.Value.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => (double)x.i));
        for (var pass = 0; pass < 4; pass++)
        {
            foreach (var gen in byGen.Keys.OrderBy(g => g))
            {
                double Key(Guid id)
                {
                    var neighbours = Neighbours(doc, id)
                        .Where(n => included.ContainsKey(n) && included[n] != gen)
                        .Select(n => xIndex[included[n]].TryGetValue(n, out var v) ? v : (double?)null)
                        .Where(v => v is not null).Select(v => v!.Value).ToList();
                    return neighbours.Count > 0
                        ? neighbours.Average()
                        : xIndex[gen][id];
                }
                byGen[gen] = byGen[gen].OrderBy(Key)
                    .ThenBy(id => doc.Person(id)?.BirthYear ?? int.MaxValue)
                    .ToList();
                byGen[gen] = KeepPartnersAdjacent(doc, byGen[gen]);
                for (var i = 0; i < byGen[gen].Count; i++)
                    xIndex[gen][byGen[gen][i]] = i;
            }
        }

        var minGen = byGen.Keys.Min();
        var maxCount = byGen.Values.Max(v => v.Count);
        var placements = new Dictionary<Guid, GenogramPosition>();
        foreach (var (gen, ids) in byGen)
        {
            // Centre narrower generations under the widest.
            var offset = (maxCount - ids.Count) * ColumnWidth / 2.0;
            for (var i = 0; i < ids.Count; i++)
                placements[ids[i]] = new GenogramPosition(
                    ids[i], gen,
                    Margin + offset + i * ColumnWidth,
                    Margin + (gen - minGen) * RowHeight);
        }

        return new GenogramLayoutResult(
            focusId, placements,
            Margin * 2 + Math.Max(0, maxCount - 1) * ColumnWidth,
            Margin * 2 + (byGen.Keys.Max() - minGen) * RowHeight + 60);
    }

    private static IEnumerable<Guid> Neighbours(GenogramDocument doc, Guid id)
    {
        foreach (var l in doc.ParentLinks)
        {
            if (l.ChildId == id) yield return l.ParentId;
            if (l.ParentId == id) yield return l.ChildId;
        }
    }

    /// <summary>Move each union partner directly beside the first-placed
    /// partner in the same generation (partners side by side).</summary>
    private static List<Guid> KeepPartnersAdjacent(GenogramDocument doc, List<Guid> ids)
    {
        var result = new List<Guid>();
        var placed = new HashSet<Guid>();
        foreach (var id in ids)
        {
            if (!placed.Add(id)) continue;
            result.Add(id);
            foreach (var u in doc.Unions)
            {
                var partner = u.PartnerA == id ? u.PartnerB
                    : u.PartnerB == id ? u.PartnerA : Guid.Empty;
                if (partner != Guid.Empty && ids.Contains(partner) && placed.Add(partner))
                    result.Add(partner);
            }
        }
        return result;
    }
}
