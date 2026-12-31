using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Validation;

namespace Genealogy.Gedcom.Parsing;

public sealed class GedcomReader
{
    public GedcomParseResult Parse(
        string path, ZipPassword? password = null)
    {
        var result =
            new GedcomParseResult();

        var lines =
            new List<GedcomLine>();

        int lineNumber = 0;

        // Plain .ged, .gdz GEDZIP, or zip wrapping a single .ged.
        using var stream = GedcomContainer.OpenGedcom(path, password);
        using var reader = new StreamReader(stream,
            System.Text.Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            lineNumber++;

            if (string.IsNullOrWhiteSpace(line))
                continue;

            try
            {
                lines.Add(
                    GedcomLineParser.Parse(
                        line,
                        lineNumber));
            }
            catch (Exception ex)
            {
                result.Issues.Add(
                    new GedcomIssue
                    {
                        Severity =
                            GedcomSeverity.Error,

                        LineNumber =
                            lineNumber,

                        Message =
                            ex.Message
                    });
            }
        }

        if (result.HasErrors)
            return result;

        try
        {
            var document =
                new GedcomTreeBuilder()
                    .Build(lines);

            GedcomTextProcessor.Process(
                document);

            result.Document =
                document;

            new GedcomValidator()
                .Validate(
                    document,
                    result);

            new Gedcom551TagValidator()
                .Validate(
                    document,
                    result);

            new GedcomReferenceResolver()
                .Validate(
                    document,
                    result);
        }
        catch (Exception ex)
        {
            result.Issues.Add(
                new GedcomIssue
                {
                    Severity =
                        GedcomSeverity.Error,

                    Message =
                        ex.Message
                });
        }

        return result;
    }
}
