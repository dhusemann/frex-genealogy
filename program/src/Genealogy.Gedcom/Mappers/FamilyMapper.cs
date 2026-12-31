using Genealogy.Domain;
using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Mappers;

public static class FamilyMapper
{
    public static Family Map(
        GedcomNode familyNode)
    {
        ArgumentNullException.ThrowIfNull(
            familyNode);

        if (familyNode.Tag != "FAM")
        {
            throw new ArgumentException(
                "Node must be a FAM record.",
                nameof(familyNode));
        }

        var family = new Family
        {
            Id = Guid.NewGuid(),
            XrefId = familyNode.XrefId ?? string.Empty
        };

        foreach (var child in familyNode.Children)
        {
            switch (child.Tag)
            {
                case "HUSB":
                    family.HusbandRef =
                        child.Value;
                    break;

                case "WIFE":
                    family.WifeRef =
                        child.Value;
                    break;

                case "CHIL":

                    if (!string.IsNullOrWhiteSpace(
                            child.Value))
                    {
                        family.ChildRefs.Add(
                            child.Value);
                    }

                    break;

                case "MARR":

                    family.MarriageDate =
                        GetDateValue(child);

                    break;

                case "DIV":

                    family.DivorceDate =
                        GetDateValue(child);

                    break;
            }
        }

        return family;
    }

    private static string? GetDateValue(
        GedcomNode eventNode)
    {
        return eventNode.Children
            .FirstOrDefault(x => x.Tag == "DATE")
            ?.Value;
    }
}
