using System.Globalization;

namespace Genealogy.Gedcom.Dates;

public static class GedcomDateParser
{
    public static bool TryParse(
        string value,
        out GedcomDate date)
    {
        date = new GedcomDate
        {
            OriginalText = value
        };

        if (DateOnly.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed))
        {
            date.ExactDate = parsed;
            return true;
        }

        return false;
    }
}
