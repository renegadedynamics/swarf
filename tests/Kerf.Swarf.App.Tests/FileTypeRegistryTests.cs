using Microsoft.Win32;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The registry work behind Windows' .swarf file type (FileTypeRegistry), run for real against a throwaway tree under
/// HKEY_CURRENT_USER\Software\SwarfTests, with Classes and FileExts of its own, deleted afterwards. It runs only on
/// Windows (CI's windows-latest job); elsewhere there is no registry and it returns at once. What is decided is
/// FileTypeClaimTests', on every platform; this proves the keys read and written are the ones decided on.
/// </summary>
public sealed class FileTypeRegistryTests
{
    private const string Program = @"C:\Users\maker\AppData\Local\Swarf\current\Swarf.exe";
    private const string Icon = @"C:\Users\maker\AppData\Local\Swarf\current\swarf-document.ico";

    [Fact]
    public void The_installer_the_updater_and_the_uninstaller_do_what_was_decided_in_a_real_registry()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var root = $@"Software\SwarfTests\{Guid.NewGuid():N}";
        try
        {
            using var classes = Registry.CurrentUser.CreateSubKey($@"{root}\Classes");
            using var fileExts = Registry.CurrentUser.CreateSubKey($@"{root}\FileExts");

            // Installed: registered, and then it's this Swarf's, with the command and icon as written.
            Assert.True(FileTypeRegistry.Associate(classes, fileExts, Program, Icon, afterUpdate: false));
            Assert.Equal(FileTypeClaim.Standing.Ours, FileTypeRegistry.Standing(classes, fileExts, Program));
            using (var command = classes.OpenSubKey(@"Swarf.Graph\shell\open\command"))
            {
                Assert.Equal($"\"{Program}\" \"%1\"", command?.GetValue("") as string);
            }

            using (var icon = classes.OpenSubKey(@"Swarf.Graph\DefaultIcon"))
            {
                Assert.Equal(Icon, icon?.GetValue("") as string);
            }

            // Another copy of Swarf, elsewhere, finds it isn't its own.
            Assert.Equal(FileTypeClaim.Standing.Elsewhere, FileTypeRegistry.Standing(classes, fileExts, @"D:\Swarf\Swarf.exe"));

            // The command deleted: Swarf's claim has lost its command, so it's missing, and an update puts it back.
            classes.DeleteSubKeyTree(@"Swarf.Graph\shell", throwOnMissingSubKey: true);
            Assert.Equal(FileTypeClaim.Standing.Missing, FileTypeRegistry.Standing(classes, fileExts, Program));
            Assert.True(FileTypeRegistry.Associate(classes, fileExts, Program, Icon, afterUpdate: true));
            Assert.Equal(FileTypeClaim.Standing.Ours, FileTypeRegistry.Standing(classes, fileExts, Program));

            // Another program's id written into .swarf: elsewhere; an update leaves it, and so does the uninstaller.
            using (var extension = classes.CreateSubKey(".swarf"))
            {
                extension.SetValue("", "Editor.Document");
            }

            Assert.Equal(FileTypeClaim.Standing.Elsewhere, FileTypeRegistry.Standing(classes, fileExts, Program));
            Assert.False(FileTypeRegistry.Associate(classes, fileExts, Program, Icon, afterUpdate: true));
            Assert.False(FileTypeRegistry.Unregister(classes, Program));
            using (var extension = classes.OpenSubKey(".swarf"))
            {
                Assert.Equal("Editor.Document", extension?.GetValue("") as string);
            }

            // Put back as Swarf's, then the maker chooses another program in Open with (Explorer's UserChoice): an update
            // leaves the choice alone, writing nothing.
            FileTypeRegistry.Register(classes, Program, Icon);
            using (var choice = fileExts.CreateSubKey(@".swarf\UserChoice"))
            {
                choice.SetValue("ProgId", "Applications\\Editor.exe");
            }

            Assert.Equal(FileTypeClaim.Standing.Elsewhere, FileTypeRegistry.Standing(classes, fileExts, Program));
            using (var command = classes.CreateSubKey(@"Swarf.Graph\shell\open\command"))
            {
                command.SetValue("", "changed by hand");
            }

            Assert.False(FileTypeRegistry.Associate(classes, fileExts, Program, Icon, afterUpdate: true));
            using (var command = classes.OpenSubKey(@"Swarf.Graph\shell\open\command"))
            {
                Assert.Equal("changed by hand", command?.GetValue("") as string); // not rewritten
            }

            // Uninstalling with that choice still made: Swarf's own classes go all the same, as they'd open a program
            // that's gone (only the update's decision respects UserChoice), and Explorer's choice is the maker's, left.
            FileTypeRegistry.Register(classes, Program, Icon);
            Assert.True(FileTypeRegistry.Unregister(classes, Program));
            Assert.Null(classes.OpenSubKey(".swarf"));
            Assert.Null(classes.OpenSubKey("Swarf.Graph"));
            using (var choice = fileExts.OpenSubKey(@".swarf\UserChoice"))
            {
                Assert.Equal("Applications\\Editor.exe", choice?.GetValue("ProgId") as string);
            }

            // The choice taken away again, Swarf's own once more: the uninstaller removes Swarf's keys and only those.
            fileExts.DeleteSubKeyTree(".swarf");
            FileTypeRegistry.Register(classes, Program, Icon);
            using (var other = classes.CreateSubKey(".step"))
            {
                other.SetValue("", "Other.Step");
            }

            Assert.True(FileTypeRegistry.Unregister(classes, Program));
            Assert.Null(classes.OpenSubKey(".swarf"));
            Assert.Null(classes.OpenSubKey("Swarf.Graph"));
            using (var other = classes.OpenSubKey(".step"))
            {
                Assert.Equal("Other.Step", other?.GetValue("") as string);
            }

            Assert.Equal(FileTypeClaim.Standing.Missing, FileTypeRegistry.Standing(classes, fileExts, Program));
            TestContext.Current.TestOutputHelper?.WriteLine($@"Ran on Windows against HKEY_CURRENT_USER\{root}.");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
            using var tests = Registry.CurrentUser.OpenSubKey(@"Software\SwarfTests");
            if (tests is { SubKeyCount: 0, ValueCount: 0 })
            {
                Registry.CurrentUser.DeleteSubKey(@"Software\SwarfTests", throwOnMissingSubKey: false);
            }
        }

        Assert.Null(Registry.CurrentUser.OpenSubKey(root));
    }
}
