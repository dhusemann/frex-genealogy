// GEDZIP (.gdz), plain-zip, password-protected zip and FTM-backup
// (.ftmb) container reading (2026-12-29; protected zip + FTM
// 2026-12-30). GEDCOM 7 defines GEDZIP: a zip holding gedcom.ged
// plus media. Ancestry-style exports are a plain zip holding a
// single .ged. FTM backups (.ftmb) are zip containers holding the
// .ftm tree file plus media (and sometimes a .ged). All are read
// the same way: gedcom.ged entry if present, else the single
// .ged/.gedcom entry. Detection is by extension OR PK zip magic,
// so an upload saved under a .ged temp name still opens.
// Encrypted entries (ZipCrypto / WinZip AES) need a ZipPassword;
// see ProtectedZip. The returned stream owns the archive and file.
using System.IO.Compression;

namespace Genealogy.Gedcom.Parsing;

public static class GedcomContainer
{
    public static bool HasZipMagic(Stream stream)
    {
        if (!stream.CanSeek || stream.Length - stream.Position < 4)
            return false;
        var pos = stream.Position;
        Span<byte> head = stackalloc byte[4];
        var read = stream.Read(head);
        stream.Position = pos;
        return read == 4 && head[0] == (byte)'P' && head[1] == (byte)'K'
            && head[2] == 3 && head[3] == 4;
    }

    public static bool IsZipContainer(string path)
    {
        var ext = Path.GetExtension(path);
        if (ext.Equals(".gdz", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".ftmb", StringComparison.OrdinalIgnoreCase))
            return true;
        using var file = File.OpenRead(path);
        return HasZipMagic(file);
    }

    /// <summary>True when any entry is password-protected.
    /// Entry names/sizes are readable without the password.</summary>
    public static bool IsEncrypted(string path) =>
        ProtectedZip.InspectFile(path)?.IsEncrypted ?? false;

    public static bool IsEncrypted(byte[] content) =>
        ProtectedZip.InspectBytes(content)?.IsEncrypted ?? false;

    /// <summary>Open the GEDCOM text stream inside path, whether it
    /// is a plain .ged, a .gdz GEDZIP, a zip wrapping one .ged, a
    /// password-protected zip (password required), or an .ftmb
    /// backup that embeds a .ged.</summary>
    public static Stream OpenGedcom(string path, ZipPassword? password = null)
    {
        var file = File.OpenRead(path);
        try
        {
            if (!HasZipMagic(file)) return file;
            return OpenGedcomFromZip(file, leaveOpen: false, password);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>Same, for an in-memory/seekable stream (uploads).</summary>
    public static Stream OpenGedcom(
        Stream stream, bool leaveOpen = false, ZipPassword? password = null)
    {
        if (!HasZipMagic(stream)) return stream;
        return OpenGedcomFromZip(stream, leaveOpen, password);
    }

    private static Stream OpenGedcomFromZip(
        Stream stream, bool leaveOpen, ZipPassword? password)
    {
        var info = ProtectedZip.Inspect(stream);
        if (info is { IsEncrypted: true })
        {
            // Decrypt fully first (wrong password = clear error,
            // no partial read), then hand back the plain stream.
            var name = SelectGedcomEntryName(
                info.Entries.Select(e => e.Name));
            var decrypted = ProtectedZip.DecryptEntryToTempFile(
                stream, name, password);
            return leaveOpen ? decrypted
                : new OwningStream(decrypted, stream, null);
        }
        var archive = new ZipArchive(stream, ZipArchiveMode.Read,
            leaveOpen);
        try
        {
            var entry = FindGedcomEntry(archive);
            return new OwningStream(entry.Open(), archive,
                leaveOpen ? null : stream);
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    /// <summary>gedcom.ged if present, else the single .ged entry.
    /// Multiple .ged entries with no gedcom.ged is an error, not a
    /// guess; an .ftmb with only an .ftm tree says so plainly.</summary>
    public static string SelectGedcomEntryName(IEnumerable<string> names)
    {
        var all = names.ToArray();
        var exact = all.FirstOrDefault(n =>
            n.Equals("gedcom.ged", StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var gedEntries = all.Where(n =>
            n.EndsWith(".ged", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(".gedcom",
                StringComparison.OrdinalIgnoreCase)).ToArray();
        if (gedEntries.Length == 1) return gedEntries[0];
        if (gedEntries.Length > 1)
            throw new InvalidDataException(
                "Zip contains multiple .ged entries and no gedcom.ged: "
                + string.Join(", ", gedEntries));
        var ftm = all.FirstOrDefault(n =>
            n.EndsWith(".ftm", StringComparison.OrdinalIgnoreCase));
        if (ftm is not null)
            throw new InvalidDataException(
                $"Container holds an FTM tree file ('{ftm}') and no "
                + "GEDCOM entry. Probe it as FTM (ftm-probe) or export "
                + "GEDCOM from Family Tree Maker; the .ftm schema is "
                + "not imported directly.");
        throw new InvalidDataException(
            "Zip/GEDZIP contains no gedcom.ged or .ged entry.");
    }

    public static ZipArchiveEntry FindGedcomEntry(ZipArchive archive)
    {
        var name = SelectGedcomEntryName(
            archive.Entries.Select(e => e.FullName));
        return archive.Entries.First(e => e.FullName == name);
    }

    /// <summary>Non-GEDCOM entries (media etc.) to preserve when a
    /// .gdz is fixed into a new .gdz. Empty for plain .ged input.
    /// Names are readable even when entries are encrypted.</summary>
    public static IReadOnlyList<string> OtherEntryNames(string path)
    {
        if (!IsZipContainer(path)) return [];
        var info = ProtectedZip.InspectFile(path);
        if (info is null) return [];
        var gedcom = SelectGedcomEntryName(info.Entries.Select(e => e.Name));
        return info.Entries
            .Where(e => e.Name != gedcom && !e.IsDirectory)
            .Select(e => e.Name).ToArray();
    }

    /// <summary>Copy every non-GEDCOM entry from input zip into an
    /// output archive being written (media preservation). Encrypted
    /// entries are decrypted with the password; the output archive
    /// is plain (not password-protected).</summary>
    public static void CopyOtherEntries(
        string inputPath, ZipArchive output, ZipPassword? password = null)
    {
        if (!IsZipContainer(inputPath)) return;
        var info = ProtectedZip.InspectFile(inputPath);
        if (info is null) return;
        var gedcom = SelectGedcomEntryName(info.Entries.Select(e => e.Name));
        using var file = File.OpenRead(inputPath);
        if (info.IsEncrypted)
        {
            foreach (var entry in info.Entries)
            {
                if (entry.Name == gedcom || entry.IsDirectory) continue;
                file.Position = 0;
                if (entry.IsEncrypted)
                {
                    ProtectedZip.CopyEntryDecrypted(
                        file, entry.Name, password, output);
                }
                else
                {
                    using var archive = new ZipArchive(
                        file, ZipArchiveMode.Read, leaveOpen: true);
                    var source = archive.GetEntry(entry.Name)
                        ?? throw new InvalidDataException(
                            $"Entry '{entry.Name}' vanished from container.");
                    var copy = output.CreateEntry(entry.Name,
                        CompressionLevel.Optimal);
                    using var from = source.Open();
                    using var to = copy.Open();
                    from.CopyTo(to);
                }
            }
            return;
        }
        using var plain = new ZipArchive(file, ZipArchiveMode.Read);
        foreach (var entry in plain.Entries)
        {
            if (entry.FullName == gedcom || entry.Name.Length == 0)
                continue;
            var copy = output.CreateEntry(entry.FullName,
                CompressionLevel.Optimal);
            using var from = entry.Open();
            using var to = copy.Open();
            from.CopyTo(to);
        }
    }

    /// <summary>If content is a zip/GEDZIP/protected zip/.ftmb,
    /// return the GEDCOM entry bytes; otherwise return content
    /// unchanged. For import dialogs that receive uploads as byte
    /// arrays. Encrypted content needs the password.</summary>
    public static byte[] ExtractGedcomBytes(
        byte[] content, ZipPassword? password = null)
    {
        if (content.Length < 4 || content[0] != (byte)'P'
            || content[1] != (byte)'K')
            return content;
        using var input = new MemoryStream(content);
        using var gedcom = OpenGedcom(input, password: password);
        using var output = new MemoryStream();
        gedcom.CopyTo(output);
        return output.ToArray();
    }

    private sealed class OwningStream(
        Stream inner, IDisposable owner, IDisposable? alsoOwn) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) =>
            inner.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => inner.Read(buffer);
        public override long Seek(long offset, SeekOrigin origin) =>
            inner.Seek(offset, origin);
        public override void SetLength(long value) =>
            throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                owner.Dispose();
                alsoOwn?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
