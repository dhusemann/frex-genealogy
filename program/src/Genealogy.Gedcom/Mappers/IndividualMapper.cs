using Genealogy.Domain;
using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Mappers;

public static class IndividualMapper
{
    public static Person Map(
        GedcomNode individualNode)
    {
        ArgumentNullException.ThrowIfNull(
            individualNode);

        if (individualNode.Tag != "INDI")
        {
            throw new ArgumentException(
                "Node must be an INDI record.",
                nameof(individualNode));
        }

        var person = new Person
        {
            Id = Guid.NewGuid(),
            XrefId = individualNode.XrefId ?? string.Empty
        };

        foreach (var child in individualNode.Children)
        {
            switch (child.Tag)
            {
                case "NAME":
                    MapName(
                        child.Value,
                        person);
                    break;

                case "SEX":
                    person.Sex =
                        child.Value;
                    break;

                case "BIRT":
                    person.BirthDate =
                        GetDateValue(child);
                    break;

                case "DEAT":
                    person.DeathDate =
                        GetDateValue(child);
                    break;

                case "FAMC":
                    if (!string.IsNullOrWhiteSpace(
                            child.Value))
                    {
                        person.FamilyChildRefs.Add(
                            child.Value);
                    }
                    break;

                case "FAMS":
                    if (!string.IsNullOrWhiteSpace(
                            child.Value))
                    {
                        person.FamilySpouseRefs.Add(
                            child.Value);
                    }
                    break;
            }
        }

        return person;
    }

    private static void MapName(
        string? value,
        Person person)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        int firstSlash =
            value.IndexOf('/');

        int secondSlash =
            value.LastIndexOf('/');

        if (firstSlash >= 0 &&
            secondSlash > firstSlash)
        {
            person.GivenName =
                value[..firstSlash]
                    .Trim();

            person.Surname =
                value[(firstSlash + 1)..secondSlash]
                    .Trim();
        }
        else
        {
            person.GivenName =
                value.Trim();
        }
    }

    private static string? GetDateValue(
        GedcomNode eventNode)
    {
        return eventNode.Children
            .FirstOrDefault(c => c.Tag == "DATE")
            ?.Value;
    }
}
