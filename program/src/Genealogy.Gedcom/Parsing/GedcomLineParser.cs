using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Parsing;

public static class GedcomLineParser
{
    public static GedcomLine Parse(
        string line,
        int lineNumber)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            throw new FormatException(
                $"Empty GEDCOM line at {lineNumber}");
        }

        string[] parts =
            line.Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 2)
        {
            throw new FormatException(
                $"Invalid GEDCOM line {lineNumber}");
        }

        if (!int.TryParse(
                parts[0],
                out var level))
        {
            throw new FormatException(
                $"Invalid level at line {lineNumber}");
        }

        string? xrefId = null;
        string tag;
        string? value = null;

        //
        // GEDCOM record declaration:
        //
        // 0 @I1@ INDI
        //
        if (parts.Length >= 3 &&
            parts[1].StartsWith('@') &&
            parts[1].EndsWith('@'))
        {
            xrefId = parts[1];

            tag = parts[2];

            if (parts.Length > 3)
            {
                value = string.Join(
                    " ",
                    parts.Skip(3));
            }
        }
        else
        {
            //
            // GEDCOM value line:
            //
            // 1 NAME John /Smith/
            // 1 HUSB @I1@
            //
            tag = parts[1];

            if (parts.Length > 2)
            {
                value = string.Join(
                    " ",
                    parts.Skip(2));
            }
        }

        return new GedcomLine
        {
            LineNumber = lineNumber,
            Level = level,
            XrefId = xrefId,
            Tag = tag,
            Value = value,
            Raw = line
        };
    }
}
