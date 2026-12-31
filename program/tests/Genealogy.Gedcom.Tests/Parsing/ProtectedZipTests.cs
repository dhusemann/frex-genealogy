// Password-protected zip + .ftmb container tests (2026-12-30).
// Encrypted fixtures are created in-test with SharpZipLib
// (synthetic GEDCOM, fictional people, throwaway password).
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Genealogy.Gedcom.Editing;
using Genealogy.Gedcom.Parsing;
using Genealogy.Gedcom.Validation;
using ICSharpCode.SharpZipLib.Zip;
using Xunit;

namespace Genealogy.Gedcom.Tests.Parsing;

public sealed class ProtectedZipTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"protected-zip-{Guid.NewGuid():N}");
    private const string Password = "correct horse battery staple";
    private const string Gedcom =
        "0 HEAD\n1 GEDC\n2 VERS 5.5.1\n1 CHAR UTF-8\n"
        + "0 @I1@ INDI\n1 NAME Jane /Doe/\n1 BIRT\n2 DATE 1 JAN 1900\n"
        + "1 DEAT\n2 DATE 2 FEB 1980\n0 TRLR\n";

    public ProtectedZipTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string WriteProtectedZip(
        string name, int aesKeySize, bool withMedia = false)
    {
        var path = Path.Combine(_dir, name);
        using var file = File.Create(path);
        using var zip = new ZipOutputStream(file)
        {
            Password = Password,
        };
        zip.SetLevel(9);
        var entry = new ZipEntry("tree.ged") { AESKeySize = aesKeySize };
        zip.PutNextEntry(entry);
        var bytes = Encoding.UTF8.GetBytes(Gedcom);
        zip.Write(bytes, 0, bytes.Length);
        zip.CloseEntry();
        if (withMedia)
        {
            var media = new ZipEntry("media/pic.jpg")
            {
                AESKeySize = aesKeySize,
            };
            zip.PutNextEntry(media);
            zip.Write([9, 8, 7, 6], 0, 4);
            zip.CloseEntry();
        }
        zip.Finish();
        return path;
    }

    [Fact]
    public void ZipCrypto_Detected_AndOpensWithPassword()
    {
        var path = WriteProtectedZip("crypto.zip", aesKeySize: 0);
        GedcomContainer.IsEncrypted(path).Should().BeTrue();
        var info = ProtectedZip.InspectFile(path)!;
        info.EncryptionSummary.Should().Contain("ZipCrypto");
        using var password = ZipPassword.FromString(Password);
        var report = new GedcomStreamValidator()
            .ValidateFile(path, password: password);
        report.Stats.Individuals.Should().Be(1);
        report.Errors.Should().Be(0);
    }

    [Fact]
    public void WinZipAes256_Detected_AndOpensWithPassword()
    {
        var path = WriteProtectedZip("aes.zip", aesKeySize: 256);
        var info = ProtectedZip.InspectFile(path)!;
        info.IsEncrypted.Should().BeTrue();
        info.EncryptionSummary.Should().Contain("WinZip AES-256");
        using var password = ZipPassword.FromString(Password);
        using var stream = GedcomContainer.OpenGedcom(path, password);
        using var reader = new StreamReader(stream);
        reader.ReadToEnd().Should().Contain("Jane /Doe/");
    }

    [Fact]
    public void MissingPassword_ClearError_NothingParsed()
    {
        var path = WriteProtectedZip("nopw.zip", aesKeySize: 256);
        var act = () => new GedcomStreamValidator().ValidateFile(path);
        act.Should().Throw<EncryptedZipException>()
            .Where(e => e.Failure == EncryptedZipFailure.PasswordRequired)
            .WithMessage("*password is required*Nothing was imported*");
    }

    [Fact]
    public void WrongPassword_ClearError_PasswordNotInMessage()
    {
        var path = WriteProtectedZip("wrong.zip", aesKeySize: 256);
        using var wrong = ZipPassword.FromString("hunter2-wrong");
        var act = () => GedcomContainer.OpenGedcom(path, wrong);
        act.Should().Throw<EncryptedZipException>()
            .Where(e => e.Failure == EncryptedZipFailure.WrongPassword)
            .WithMessage("*Wrong password*")
            .Which.Message.Should().NotContain("hunter2")
            .And.NotContain(Password);
    }

    [Fact]
    public void WrongPasswordZipCrypto_AlsoClearError()
    {
        var path = WriteProtectedZip("wrong-crypto.zip", aesKeySize: 0);
        using var wrong = ZipPassword.FromString("not-it-at-all");
        var act = () => GedcomContainer.ExtractGedcomBytes(
            File.ReadAllBytes(path), wrong);
        act.Should().Throw<EncryptedZipException>()
            .Where(e => e.Failure == EncryptedZipFailure.WrongPassword);
    }

    [Fact]
    public void ZipPassword_ToStringAndClear_NeverReveal()
    {
        var password = ZipPassword.FromString(Password)!;
        password.ToString().Should().NotContain("correct");
        password.Dispose();
        password.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Fix_ProtectedInput_OutputPlain_MediaPreserved()
    {
        var input = WriteProtectedZip("fix-in.zip", 256, withMedia: true);
        var output = Path.Combine(_dir, "fixed.gdz");
        using var password = ZipPassword.FromString(Password);
        var fix = new GedcomFixer().FixFile(
            input, output, dryRun: false, password: password);
        fix.InputWasEncrypted.Should().BeTrue();
        fix.OutputIsProtected.Should().BeFalse();
        GedcomContainer.IsEncrypted(output).Should().BeFalse();
        using var archive = System.IO.Compression.ZipFile.OpenRead(output);
        archive.Entries.Select(e => e.FullName)
            .Should().Contain(["gedcom.ged", "media/pic.jpg"]);
        new GedcomStreamValidator().ValidateFile(output)
            .Stats.Individuals.Should().Be(1);
    }

    [Fact]
    public void FtmbWithEmbeddedGedcom_Opens_FtmbTreeOnly_SaysSo()
    {
        var withGed = Path.Combine(_dir, "backup.ftmb");
        using (var file = File.Create(withGed))
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
        {
            var ged = archive.CreateEntry("tree.ged");
            using (var w = new StreamWriter(ged.Open())) w.Write(Gedcom);
            var ftm = archive.CreateEntry("tree.ftm");
            using (var s = ftm.Open()) s.Write([1, 2, 3], 0, 3);
        }
        GedcomContainer.IsZipContainer(withGed).Should().BeTrue();
        using (var stream = GedcomContainer.OpenGedcom(withGed))
        using (var reader = new StreamReader(stream))
            reader.ReadToEnd().Should().Contain("0 HEAD");

        var treeOnly = Path.Combine(_dir, "tree-only.ftmb");
        using (var file = File.Create(treeOnly))
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
        {
            var ftm = archive.CreateEntry("tree.ftm");
            using var s = ftm.Open();
            s.Write([1, 2, 3], 0, 3);
        }
        var act = () => GedcomContainer.OpenGedcom(treeOnly);
        act.Should().Throw<InvalidDataException>()
            .WithMessage("*FTM tree file*export GEDCOM*");
    }
}
