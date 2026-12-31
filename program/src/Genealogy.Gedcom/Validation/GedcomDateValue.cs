// GEDCOM date parsing for validation + editor normalization.
// Handles exact/month/year precision, ABT/CAL/EST, BEF/AFT,
// BET..AND, FROM..TO, ISO yyyy-mm-dd, and "5 Dec 1967" / "Dec 5, 1967".
// Plausibility checks only fire on precise, non-approximate dates.
using System.Globalization;
using System.Text.RegularExpressions;

namespace Genealogy.Gedcom.Validation;

public enum GedcomDatePrecision
{
    Year,
    Month,
    Day,
}

public sealed record GedcomDateValue(
    string Original,
    DateOnly Earliest,
    DateOnly Latest,
    GedcomDatePrecision Precision,
    bool IsApproximate,
    bool IsRange,
    string Normalized);

public static partial class GedcomDateValueParser
{
    private static readonly string[] Months =
        ["JAN", "FEB", "MAR", "APR", "MAY", "JUN",
         "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];

    [GeneratedRegex(@"^(\d{4})-(\d{1,2})-(\d{1,2})$")]
    private static partial Regex IsoRegex();

    [GeneratedRegex(@"^(?:(\d{1,2})\s+)?([A-Za-z]{3,9})\.?\s+(\d{3,4})$")]
    private static partial Regex DayMonthYearRegex();

    [GeneratedRegex(@"^([A-Za-z]{3,9})\.?\s+(\d{1,2}),?\s+(\d{3,4})$")]
    private static partial Regex MonthDayYearRegex();

    [GeneratedRegex(@"^(\d{3,4})$")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"^(?:[Bb]et\.?\s+)?(\d{3,4})\s*[-–—]\s*(\d{3,4})$")]
    private static partial Regex YearRangeRegex();

    public static bool TryParse(string? value, out GedcomDateValue? date)
    {
        date = null;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = string.Join(' ',
            value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var upper = text.ToUpperInvariant();

        // Ancestry-style "Bet. 1935–1940" and plain "1935-1940".
        var yearRange = YearRangeRegex().Match(text);
        if (yearRange.Success)
        {
            var y1 = int.Parse(yearRange.Groups[1].Value,
                CultureInfo.InvariantCulture);
            var y2 = int.Parse(yearRange.Groups[2].Value,
                CultureInfo.InvariantCulture);
            if (!ValidYear(y1) || !ValidYear(y2)) return false;
            date = new GedcomDateValue(
                value, new DateOnly(y1, 1, 1), new DateOnly(y2, 12, 31),
                GedcomDatePrecision.Year, true, IsRange: true,
                $"BET {y1} AND {y2}");
            return true;
        }

        // Range / period forms: keep both ends as the interval.
        foreach (var (prefix, separator) in new[]
                 { ("BET ", " AND "), ("BET. ", " AND "),
                   ("FROM ", " TO ") })
        {
            if (!upper.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var rest = text[prefix.Length..];
            var idx = rest.ToUpperInvariant()
                .IndexOf(separator, StringComparison.Ordinal);
            // No separator: FROM <date> alone is an open-ended
            // period handled below, not unparseable.
            if (idx < 0) continue;
            if (!TryParseSingle(rest[..idx], out var from) || from is null)
                return false;
            if (!TryParseSingle(rest[(idx + separator.Length)..], out var to)
                || to is null)
                return false;
            date = new GedcomDateValue(
                value, from.Earliest, to.Latest,
                (GedcomDatePrecision)Math.Min(
                    (int)from.Precision, (int)to.Precision),
                from.IsApproximate || to.IsApproximate, IsRange: true,
                prefix.Trim().TrimEnd('.') + " " + from.Normalized
                    + separator + to.Normalized);
            return true;
        }

        // GEDCOM 7 date periods may be open-ended: FROM <date> alone
        // or TO <date> alone (maximal70.ged has "DATE TO 1880").
        foreach (var prefix in new[] { "FROM ", "TO " })
        {
            if (!upper.StartsWith(prefix, StringComparison.Ordinal)
                || upper.Contains(" TO ", StringComparison.Ordinal)
                    && prefix == "FROM ")
                continue;
            if (!TryParseSingle(text[prefix.Length..], out var inner)
                || inner is null)
                return false;
            date = inner with
            {
                Original = value,
                IsApproximate = true,
                IsRange = true,
                Normalized = prefix.Trim() + " " + inner.Normalized,
            };
            return true;
        }

        foreach (var prefix in new[]
                 { "ABT ", "ABT. ", "CAL ", "CAL. ", "EST ", "EST. ",
                   "BEF ", "BEF. ", "AFT ", "AFT. " })
        {
            if (!upper.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (!TryParseSingle(text[prefix.Length..], out var inner)
                || inner is null)
                return false;
            date = inner with
            {
                Original = value,
                IsApproximate = true,
                Normalized = prefix.Trim().TrimEnd('.') + " " + inner.Normalized,
            };
            return true;
        }

        if (upper.StartsWith("INT ", StringComparison.Ordinal))
        {
            // INT <date> (<phrase>) — validate the date part only.
            var rest = text[4..];
            var paren = rest.IndexOf('(');
            if (paren > 0) rest = rest[..paren].Trim();
            if (!TryParseSingle(rest, out var inner) || inner is null)
                return false;
            date = inner with { Original = value, IsApproximate = true };
            return true;
        }

        return TryParseSingle(text, out date);
    }

    private static bool TryParseSingle(string text, out GedcomDateValue? date)
    {
        date = null;
        text = text.Trim();

        var iso = IsoRegex().Match(text);
        if (iso.Success)
            return TryDay(text,
                int.Parse(iso.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(iso.Groups[2].Value, CultureInfo.InvariantCulture),
                int.Parse(iso.Groups[3].Value, CultureInfo.InvariantCulture),
                out date);

        var dmy = DayMonthYearRegex().Match(text);
        if (dmy.Success && MonthNumber(dmy.Groups[2].Value) is { } month)
        {
            var year = int.Parse(dmy.Groups[3].Value,
                CultureInfo.InvariantCulture);
            if (dmy.Groups[1].Success)
                return TryDay(text, year, month,
                    int.Parse(dmy.Groups[1].Value,
                        CultureInfo.InvariantCulture), out date);
            if (!ValidYear(year)) return false;
            var first = new DateOnly(year, month, 1);
            date = new GedcomDateValue(
                text, first, first.AddMonths(1).AddDays(-1),
                GedcomDatePrecision.Month, false, false,
                $"{Months[month - 1]} {year}");
            return true;
        }

        var mdy = MonthDayYearRegex().Match(text);
        if (mdy.Success && MonthNumber(mdy.Groups[1].Value) is { } m2)
            return TryDay(text,
                int.Parse(mdy.Groups[3].Value, CultureInfo.InvariantCulture),
                m2,
                int.Parse(mdy.Groups[2].Value, CultureInfo.InvariantCulture),
                out date);

        var yearOnly = YearRegex().Match(text);
        if (yearOnly.Success)
        {
            var year = int.Parse(yearOnly.Groups[1].Value,
                CultureInfo.InvariantCulture);
            if (!ValidYear(year)) return false;
            date = new GedcomDateValue(
                text, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31),
                GedcomDatePrecision.Year, false, false,
                year.ToString(CultureInfo.InvariantCulture));
            return true;
        }

        return false;
    }

    private static bool TryDay(
        string original, int year, int month, int day,
        out GedcomDateValue? date)
    {
        date = null;
        if (!ValidYear(year) || month is < 1 or > 12 || day is < 1 or > 31)
            return false;
        try
        {
            var exact = new DateOnly(year, month, day);
            date = new GedcomDateValue(
                original, exact, exact, GedcomDatePrecision.Day,
                false, false, $"{day} {Months[month - 1]} {year}");
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static bool ValidYear(int year) => year is >= 1 and <= 9999;

    private static int? MonthNumber(string name)
    {
        var key = name[..Math.Min(3, name.Length)].ToUpperInvariant();
        var idx = Array.IndexOf(Months, key);
        return idx < 0 ? null : idx + 1;
    }

    /// <summary>GEDCOM 7 extension-calendar date: a calendar token
    /// such as FRENCH_R or a custom _CALENDAR/_MONTH token (official
    /// maximal70.ged / extensions.ged). Syntactically valid, but not
    /// convertible to a Gregorian interval, so plausibility checks
    /// skip it instead of calling it unparseable.</summary>
    public static bool IsExtensionDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        foreach (var token in value.Trim().Split(' ',
                     StringSplitOptions.RemoveEmptyEntries))
        {
            var t = token.Trim().ToUpperInvariant();
            if (t.StartsWith('_') || t is "FRENCH_R" or "JULIAN"
                or "HEBREW" or "GREGORIAN")
                return true;
        }
        return false;
    }

    /// <summary>True when the value is already in standard GEDCOM form.</summary>
    public static bool IsStandardForm(string value) =>
        TryParse(value, out var date) && date is not null
        && string.Equals(value.Trim(), date.Normalized,
            StringComparison.Ordinal);
}
