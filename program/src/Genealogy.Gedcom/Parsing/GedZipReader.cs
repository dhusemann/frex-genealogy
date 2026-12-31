using System.IO.Compression;

namespace Genealogy.Gedcom.Parsing;

public sealed class GedZipReader
    : IContainerReader
{
    private readonly string _path;

    public GedZipReader(string path)
    {
        _path = path;
    }

    public Stream OpenGedcom()
    {
        var archive =
            ZipFile.OpenRead(_path);

        var entry =
            archive.GetEntry("gedcom.ged")
            ?? throw new InvalidDataException(
                "Missing gedcom.ged");

        return entry.Open();
    }
}
