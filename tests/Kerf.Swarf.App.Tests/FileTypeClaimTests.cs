using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Whether Windows' .swarf file type is still Swarf's (FileTypeClaim), which decides whether an update registers
/// it again: from the registry's strings, on every platform.</summary>
public sealed class FileTypeClaimTests
{
    private const string Program = @"C:\Users\me\AppData\Local\Swarf\current\Swarf.exe", ProgId = "Swarf.Graph";

    private static FileTypeClaim.Standing Judge(string? extension, string? command, string? userChoice = null) =>
        FileTypeClaim.Judge(extension, command, userChoice, Program, ProgId);

    [Fact]
    public void Swarfs_own_registration_is_ours_and_may_be_refreshed()
    {
        Assert.Equal("\"" + Program + "\" \"%1\"", FileTypeClaim.OpenCommand(Program));
        Assert.Equal(FileTypeClaim.Standing.Ours, Judge(ProgId, FileTypeClaim.OpenCommand(Program)));
        Assert.Equal(FileTypeClaim.Standing.Ours, Judge("swarf.graph", FileTypeClaim.OpenCommand(Program.ToUpperInvariant())));
        Assert.Equal(FileTypeClaim.Standing.Ours, Judge(ProgId, FileTypeClaim.OpenCommand(Program), userChoice: ProgId));
    }

    [Fact]
    public void Nothing_registered_or_Swarfs_claim_without_its_command_is_missing()
    {
        Assert.Equal(FileTypeClaim.Standing.Missing, Judge(null, null));
        Assert.Equal(FileTypeClaim.Standing.Missing, Judge("", FileTypeClaim.OpenCommand(Program)));
        Assert.Equal(FileTypeClaim.Standing.Missing, Judge(ProgId, null));
    }

    [Fact]
    public void A_type_the_maker_pointed_elsewhere_isnt_taken_back()
    {
        // Another program's id for .swarf.
        Assert.Equal(FileTypeClaim.Standing.Elsewhere, Judge("VSCode.swarf", null));
        // Swarf's id, pointed at another copy of Swarf (a portable one's palette command).
        Assert.Equal(FileTypeClaim.Standing.Elsewhere, Judge(ProgId, FileTypeClaim.OpenCommand(@"D:\Tools\Swarf\Swarf.exe")));
        // The maker's choice in Open with, which wins over the classes whatever they say.
        Assert.Equal(FileTypeClaim.Standing.Elsewhere, Judge(ProgId, FileTypeClaim.OpenCommand(Program), userChoice: @"Applications\notepad.exe"));
        Assert.Equal(FileTypeClaim.Standing.Elsewhere, Judge(null, null, userChoice: "VSCode.swarf"));
    }
}
