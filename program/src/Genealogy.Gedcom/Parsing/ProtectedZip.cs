// Password-protected zip support (2026-12-30, Project author: "protected
// zip ged files like ftm"). System.IO.Compression cannot decrypt,
// so SharpZipLib reads traditional ZipCrypto and WinZip AES
// entries. Passwords are held only in a clearable char buffer,
// never logged, never stored, never put in an exception message,
// and cleared by the owner after use. A wrong password is a clear
// error before any parsing starts: the GEDCOM entry is fully
// decrypted (CRC/authentication checked) to a delete-on-close temp
// file first, so no partial import can happen.
using ICSharpCode.SharpZipLib.Zip;

namespace Genealogy.Gedcom.Parsing;

/// <summary>How a zip entry is encrypted.</summary>
public enum ZipEncryptionKind
{
    None,
    /// <summary>Traditional PKWARE ZipCrypto (weak, legacy).</summary>
    ZipCrypto,
    /// <summary>WinZip AES (AESKeySize 128/192/256).</summary>
    WinZipAes,
}

/// <summary>Why opening an encrypted container failed.</summary>
public enum EncryptedZipFailure
{
    PasswordRequired,
    WrongPassword,
    UnsupportedEncryption,
}

/// <summary>Encrypted container could not be opened. The message
/// never contains the password (or any guess at it).</summary>
public sealed class EncryptedZipException(
    EncryptedZipFailure failure, string message)
    : IOException(message)
{
    public EncryptedZipFailure Failure { get; } = failure;
}

/// <summary>
/// A zip password in a clearable buffer. Dispose clears it.
/// ToString never reveals it. The one unavoidable copy is the
/// string handed to SharpZipLib for the duration of an open;
/// nothing here logs or persists it.
/// </summary>
public sealed class ZipPassword : IDisposable
{
    private char[] _chars;
    private bool _cleared;

    private ZipPassword(char[] chars) => _chars = chars;

    public static ZipPassword FromChars(ReadOnlySpan<char> chars) =>
        new(chars.ToArray());

    /// <summary>From a UI form field / environment value. The
    /// caller's string is theirs; our copy is clearable.</summary>
    public static ZipPassword? FromString(string? value) =>
        string.IsNullOrEmpty(value) ? null : new(value.ToCharArray());

    public bool IsEmpty => _cleared || _chars.Length == 0;

    internal string Reveal() =>
        _cleared ? throw new ObjectDisposedException(nameof(ZipPassword))
            : new string(_chars);

    public void Clear()
    {
        Array.Clear(_chars);
        _chars = [];
        _cleared = true;
    }

    public void Dispose() => Clear();

    public override string ToString() => "ZipPassword(***)";
}

/// <summary>One entry in a zip/GEDZIP/FTM-backup container.
/// Names/sizes are readable without the password; content is not.</summary>
public sealed record ContainerEntryInfo(
    string Name, long Size, long CompressedSize, bool IsDirectory,
    ZipEncryptionKind Encryption, int AesKeySize)
{
    public bool IsEncrypted => Encryption != ZipEncryptionKind.None;
    public string Extension => Path.GetExtension(Name).ToLowerInvariant();
}

/// <summary>Inventory of a zip-family container (.zip/.gdz/.ftmb).</summary>
public sealed record ContainerInfo(
    IReadOnlyList<ContainerEntryInfo> Entries)
{
    public bool IsEncrypted => Entries.Any(e => e.IsEncrypted);
    public IReadOnlyList<ContainerEntryInfo> EncryptedEntries =>
        Entries.Where(e => e.IsEncrypted).ToArray();
    public string EncryptionSummary => !IsEncrypted ? "not encrypted"
        : string.Join(", ", EncryptedEntries
            .GroupBy(e => e.Encryption == ZipEncryptionKind.WinZipAes
                ? $"WinZip AES-{e.AesKeySize}" : "ZipCrypto")
            .Select(g => $"{g.Key} x{g.Count()}"));
}

/// <summary>SharpZipLib-backed reading of encrypted zip entries.</summary>
public static class ProtectedZip
{
    /// <summary>List entries + encryption without a password.
    /// Returns null when the stream is not a readable zip.</summary>
    public static ContainerInfo? Inspect(Stream stream)
    {
        if (!stream.CanSeek) return null;
        var pos = stream.Position;
        try
        {
            using var zip = new ZipFile(stream) { IsStreamOwner = false };
            var entries = new List<ContainerEntryInfo>();
            foreach (ZipEntry entry in zip)
            {
                entries.Add(new ContainerEntryInfo(
                    entry.Name, entry.Size, entry.CompressedSize,
                    entry.IsDirectory,
                    !entry.IsCrypted ? ZipEncryptionKind.None
                        : entry.AESKeySize > 0
                            ? ZipEncryptionKind.WinZipAes
                            : ZipEncryptionKind.ZipCrypto,
                    entry.AESKeySize));
            }
            return new ContainerInfo(entries);
        }
        catch (Exception ex) when (ex is ZipException or InvalidDataException
                                       or IOException or ArgumentException)
        {
            return null;
        }
        finally
        {
            stream.Position = pos;
        }
    }

    public static ContainerInfo? InspectFile(string path)
    {
        using var file = File.OpenRead(path);
        return GedcomContainer.HasZipMagic(file) ? Inspect(file) : null;
    }

    public static ContainerInfo? InspectBytes(byte[] content)
    {
        if (content.Length < 4 || content[0] != (byte)'P'
            || content[1] != (byte)'K')
            return null;
        using var stream = new MemoryStream(content);
        return Inspect(stream);
    }

    /// <summary>
    /// Fully decrypt one entry to a delete-on-close temp file,
    /// verifying CRC (ZipCrypto) / authentication (AES) on the way.
    /// Wrong password throws before the caller sees a single byte,
    /// so nothing is partially imported. Caller owns the stream.
    /// </summary>
    public static Stream DecryptEntryToTempFile(
        Stream container, string entryName, ZipPassword? password)
    {
        if (password is null || password.IsEmpty)
            throw new EncryptedZipException(
                EncryptedZipFailure.PasswordRequired,
                $"Entry '{entryName}' is password-protected; "
                + "a password is required and none was supplied. "
                + "Nothing was imported.");
        var temp = Path.Combine(Path.GetTempPath(),
            $"genealogy-decrypted-{Guid.NewGuid():N}.tmp");
        try
        {
            using var zip = new ZipFile(container)
            {
                IsStreamOwner = false,
                Password = password.Reveal(),
            };
            var entry = zip.GetEntry(entryName)
                ?? throw new InvalidDataException(
                    $"Entry '{entryName}' not found in container.");
            using var input = zip.GetInputStream(entry);
            var output = new FileStream(temp, FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 1 << 16,
                FileOptions.DeleteOnClose);
            try
            {
                input.CopyTo(output);
                output.Position = 0;
                return output;
            }
            catch
            {
                output.Dispose();
                throw;
            }
        }
        catch (Exception ex) when (IsPasswordFailure(ex))
        {
            TryDelete(temp);
            throw new EncryptedZipException(
                EncryptedZipFailure.WrongPassword,
                $"Wrong password for entry '{entryName}' "
                + "(or the entry is corrupt). Nothing was imported.");
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>Decrypt one entry fully into memory (uploads /
    /// embedded FTM tree). Same wrong-password guarantee.</summary>
    public static byte[] DecryptEntryToBytes(
        Stream container, string entryName, ZipPassword? password)
    {
        using var decrypted = DecryptEntryToTempFile(
            container, entryName, password);
        using var output = new MemoryStream();
        decrypted.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>Copy one (possibly encrypted) entry, decrypted,
    /// into a plain output zip archive being written. The output
    /// archive is NOT password-protected.</summary>
    public static void CopyEntryDecrypted(
        Stream container, string entryName, ZipPassword? password,
        System.IO.Compression.ZipArchive output)
    {
        using var decrypted = DecryptEntryToTempFile(
            container, entryName, password);
        var copy = output.CreateEntry(entryName,
            System.IO.Compression.CompressionLevel.Optimal);
        using var to = copy.Open();
        decrypted.CopyTo(to);
    }

    private static bool IsPasswordFailure(Exception ex) =>
        ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("CRC", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("authentication",
            StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("Invalid check",
            StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { /* delete-on-close temp; best effort */ }
        catch (UnauthorizedAccessException) { /* best effort */ }
    }
}
