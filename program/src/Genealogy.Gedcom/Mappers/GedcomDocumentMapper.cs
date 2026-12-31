using Genealogy.Domain;
using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Mappers;

public static class GedcomDocumentMapper
{
    public static IReadOnlyList<Person>
        MapIndividuals(
            GedcomDocument document)
    {
        return document.Individuals
            .Select(IndividualMapper.Map)
            .ToList();
    }

    public static IReadOnlyList<Family>
        MapFamilies(
            GedcomDocument document)
    {
        return document.Families
            .Select(FamilyMapper.Map)
            .ToList();
    }
}
