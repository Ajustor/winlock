using System;
using System.IO;
using System.Security.AccessControl;
using Xunit;

namespace WinLock.Setup.Tests;

public sealed class InstalledFolderTests : IDisposable
{
    // Rights of Program Files\<application>: full control for the system and the administrators, read for the users.
    private const string Inherited =
        "(A;ID;FA;;;S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464)(A;ID;FA;;;SY)(A;OICIIOID;GA;;;SY)" +
        "(A;ID;FA;;;BA)(A;OICIIOID;GA;;;BA)(A;ID;0x1200a9;;;BU)(A;OICIIOID;GXGR;;;BU)(A;OICIIOID;GA;;;CO)(A;ID;0x1200a9;;;AC)";

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("O:SYD:" + Inherited)]
    [InlineData("O:BAD:" + Inherited)]
    [InlineData("O:SYD:(D;;FA;;;BU)" + Inherited)]
    public void AcceptsTheRightsOfProgramFiles(string descriptor) => Assert.True(IsProtected(descriptor));

    [Theory]
    [InlineData("O:S-1-5-21-1-2-3-1001D:" + Inherited)] // The owner can always change the rights.
    [InlineData("O:BUD:" + Inherited)]
    [InlineData("D:" + Inherited)]
    [InlineData("O:SYD:(A;;0x2;;;BU)" + Inherited)] // Add a file
    [InlineData("O:SYD:(A;;0x4;;;AU)" + Inherited)] // Add a folder
    [InlineData("O:SYD:(A;;0x40;;;WD)" + Inherited)] // Delete a child
    [InlineData("O:SYD:(A;;SD;;;IU)" + Inherited)]
    [InlineData("O:SYD:(A;;WD;;;BU)" + Inherited)]
    [InlineData("O:SYD:(A;;WO;;;BU)" + Inherited)]
    [InlineData("O:SYD:(A;;GW;;;BU)" + Inherited)]
    [InlineData("O:SYD:(A;OICI;FA;;;S-1-5-21-1-2-3-1001)" + Inherited)]
    public void RefusesAnyOtherWriter(string descriptor) => Assert.False(IsProtected(descriptor));

    [Fact]
    public void ProgramFilesIsProtectedButAFolderOfTheUserIsNot()
    {
        InstalledFolder.CheckProtection(Layout.ProgramFiles, Path.Combine(Layout.ProgramFiles, "missing"));
        Refusals.Expect(ExitCode.UnprotectedFolder, () => InstalledFolder.CheckProtection(Layout.ProgramFiles, _folder.Root));
    }

    [Fact]
    public void AFirstInstallationRefusesAFolderThatItDidNotCreate()
    {
        InstalledFolder.CheckExisting(_folder.Path("missing"), isUpgrade: false);
        InstalledFolder.CheckExisting(_folder.Root, isUpgrade: false);

        _folder.Write("notes.txt");
        Refusals.Expect(ExitCode.UnknownFolder, () => InstalledFolder.CheckExisting(_folder.Root, isUpgrade: false));
        InstalledFolder.CheckExisting(_folder.Root, isUpgrade: true);

        _folder.Write(Layout.ZipManifestName);
        Refusals.Expect(ExitCode.ZipInstallation, () => InstalledFolder.CheckExisting(_folder.Root, isUpgrade: false));
        Refusals.Expect(ExitCode.ZipInstallation, () => InstalledFolder.CheckExisting(_folder.Root, isUpgrade: true));
    }

    [Fact]
    public void AProgramInUseIsSeen()
    {
        var path = _folder.Write(@"fr\WinLock.App.dll");
        _folder.Write("notes.txt");
        InstalledFolder.CheckUnused(_folder.Root, attempts: 1);
        InstalledFolder.CheckUnused(_folder.Path("missing"), attempts: 1);

        using var file = File.OpenRead(path);
        Refusals.Expect(ExitCode.FileInUse, () => InstalledFolder.CheckUnused(_folder.Root, attempts: 2));
    }

    [Fact]
    public void NoTaskWithoutTheApplication()
    {
        Refusals.Expect(ExitCode.IncompleteFolder, () => InstalledFolder.CheckComplete(_folder.Path("WinLock.App.exe")));
        InstalledFolder.CheckComplete(_folder.Write("WinLock.App.exe"));
    }

    private static bool IsProtected(string descriptor)
    {
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm(descriptor);
        return InstalledFolder.IsProtected(security);
    }
}
