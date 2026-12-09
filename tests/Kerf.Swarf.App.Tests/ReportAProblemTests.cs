using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Report a problem (C23, the owner's rulings of 1 and 2 December 2026), its parts without a window: what the zip holds
/// (the document as it stands, unless unticked; the fault log as Swarf keeps it; the versions), the maker's home folder
/// written as ~, the mail link within its length, each system's programs for the mail and the folder, and which problems
/// are faults to report, never a refusal. No program is started: the programs are a fake that records what it's asked.
/// </summary>
public sealed class ReportAProblemTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    internal static readonly DateTimeOffset At = new(2026, 12, 4, 10, 11, 12, TimeSpan.Zero);

    internal static ReportFacts Facts(string? home = "/home/maker") =>
        new(AboutInfo.From("0.2.0+0123456789abcdef", "0.10.0-offline.14"), ReportFacts.Desktop, "A test system (Arm64)", ".NET 10.0.0", home);

    private static IReadOnlyList<(string, string)> Log(params (string, string)[] files) => files;

    private static ProblemReport Report(string? name = "box.swarf", string? document = "{\"format\":4}", IReadOnlyList<(string, string)>? log = null,
                                        string? home = "/home/maker") =>
        ProblemReport.Gather(Facts(home), At, name, document is null ? null : () => document, [], 0,
                             () => log ?? [("faults.log", "2026-12-04 10:00:00Z  a fault\nat /home/maker/models/client-x/box.swarf\n")]);

    private static Dictionary<string, string> Unzipped(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var reader = new StreamReader(e.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }, StringComparer.Ordinal);
    }

    // ----- What the zip holds

    [Fact]
    public void The_zip_holds_the_document_as_it_stands_the_log_and_the_versions()
    {
        var report = Report();
        var files = Unzipped(report.Zip(includeDocument: true));

        Assert.Equal(["box.swarf", "faults.log", "versions.txt"], files.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("{\"format\":4}", files["box.swarf"]);
        Assert.Contains("a fault", files["faults.log"], StringComparison.Ordinal);
        var versions = files["versions.txt"];
        Assert.Contains("Swarf 0.2.0, commit 0123456789abcdef", versions, StringComparison.Ordinal);
        Assert.Contains("Kerf 0.10.0-offline.14", versions, StringComparison.Ordinal);
        Assert.Contains("Head: the desktop app", versions, StringComparison.Ordinal);
        Assert.Contains("System: A test system (Arm64)", versions, StringComparison.Ordinal);
        Assert.Contains("Runtime: .NET 10.0.0", versions, StringComparison.Ordinal);
        Assert.Contains("Document: box.swarf, as it stands", versions, StringComparison.Ordinal);
        Assert.Equal("swarf-report-2026-12-04-101112.zip", report.ZipName);
        // What the preview lists is what the zip holds, in its order.
        Assert.Equal(report.Files(true).Select(f => f.Name), files.Keys);
    }

    [Fact]
    public void A_document_unticked_is_left_out_and_the_versions_say_so()
    {
        var files = Unzipped(Report().Zip(includeDocument: false));
        Assert.Equal(["faults.log", "versions.txt"], files.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("Document: left out by the maker", files["versions.txt"], StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_document_open_the_zip_holds_only_the_log_and_the_versions()
    {
        var report = Report(name: null, document: null);
        Assert.Null(report.Document);
        Assert.Null(report.DocumentProblem);
        var files = Unzipped(report.Zip(includeDocument: true));
        Assert.Equal(["faults.log", "versions.txt"], files.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("Document: none open", files["versions.txt"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "untitled.swarf")]
    [InlineData("bracket.swarf", "bracket.swarf")]
    [InlineData("/Users/maker/Clients/x/bracket.swarf", "bracket.swarf")]
    [InlineData(@"C:\Users\maker\bracket.swarf", "bracket.swarf")]
    [InlineData("Bracket example", "Bracket example.swarf")]
    public void The_documents_name_in_the_zip_is_its_own_with_no_folder(string? name, string expected) =>
        Assert.Equal(expected, ProblemReport.DocumentName(name));

    [Fact]
    public void A_document_the_files_checks_refuse_is_said_and_the_report_made_without_it()
    {
        var report = ProblemReport.Gather(Facts(), At, "box.swarf", () => throw new Core.Files.GraphFileException("The graph wasn't saved, as a test asks."), [], 0, () => []);
        Assert.Null(report.Document);
        Assert.Contains("The graph wasn't saved, as a test asks.", report.DocumentProblem, StringComparison.Ordinal);
        Assert.Contains("Document: open, but it couldn't be written", Unzipped(report.Zip(true))["versions.txt"], StringComparison.Ordinal);
    }

    [Fact]
    public void A_huge_document_goes_in_whole_and_the_mail_is_the_same()
    {
        var huge = "{\"nodes\":[" + string.Join(",", Enumerable.Range(0, 200_000).Select(i => $"{{\"id\":\"n{i}\"}}")) + "]}";
        var report = Report(document: huge);
        Assert.True(huge.Length > 2_000_000);
        Assert.Equal(huge, Unzipped(report.Zip(true))["box.swarf"]);
        Assert.Equal(Report().Mail(true, false), report.Mail(true, false));
    }

    [Fact]
    public void An_empty_log_puts_none_in_the_zip_and_a_large_one_goes_in_whole()
    {
        var empty = Report(log: []);
        Assert.True(empty.LogEmpty);
        Assert.Equal(["box.swarf", "versions.txt"], Unzipped(empty.Zip(true)).Keys.Order(StringComparer.Ordinal));
        // A log file with nothing in it is no log either: the zip and the preview agree.
        var nothing = Report(log: Log(("faults.log", "")));
        Assert.True(nothing.LogEmpty);
        Assert.Equal(["box.swarf", "versions.txt"], Unzipped(nothing.Zip(true)).Keys.Order(StringComparer.Ordinal));

        var entry = "2026-12-04 10:00:00Z  Swarf 0.2.0, on Kerf 0.10.0\nDuring: a command\nSystem.InvalidOperationException: a test's fault\n\n";
        var older = string.Concat(Enumerable.Repeat(entry, 9000));
        var newer = string.Concat(Enumerable.Repeat(entry, 9001));
        var large = Report(log: Log(("faults.old.log", older), ("faults.log", newer)));
        Assert.False(large.LogEmpty);
        var files = Unzipped(large.Zip(true));
        Assert.Equal(older, files["faults.old.log"]);
        Assert.Equal(newer, files["faults.log"]);
        Assert.Equal(["faults.old.log", "faults.log"], large.Log.Select(f => f.Name)); // the older first, as it was written
    }

    [Fact]
    public void A_log_that_cant_be_read_is_said_and_the_report_made_without_it()
    {
        var report = ProblemReport.Gather(Facts(), At, "box.swarf", () => "{}", [], 0, () => throw new IOException("locked"));
        Assert.Empty(report.Log);
        Assert.Contains("couldn't be read", report.LogProblem, StringComparison.Ordinal);
        Assert.DoesNotContain("locked", report.LogProblem, StringComparison.Ordinal); // no exception's words to the maker
    }

    // ----- Personal paths

    [Fact]
    public void The_makers_home_folder_is_written_as_a_tilde_in_the_log_and_the_versions_never_a_longer_name()
    {
        var report = Report(log: Log(("faults.log", "at /home/maker/models/x.swarf\nand /home/maker\nnot /home/makers/y.swarf\n\"/home/maker\"\n")));
        Assert.Equal("at ~/models/x.swarf\nand ~\nnot /home/makers/y.swarf\n\"~\"\n", report.Log[0].Text);

        Assert.Equal(@"C:\Users\maker", ProblemReport.Private(@"C:\Users\maker", null));
        Assert.Equal(@"~\AppData\Swarf\faults.log", ProblemReport.Private(@"C:\Users\maker\AppData\Swarf\faults.log", @"C:\Users\maker"));
        Assert.Equal("~/x", ProblemReport.Private("/home/maker/x", "/home/maker/")); // a home given with its separator
    }

    [Theory]
    [InlineData("in /home/maker.", "in ~.")] // punctuation after it
    [InlineData("(/home/maker), /home/maker; /home/maker!", "(~), ~; ~!")]
    [InlineData("/home/maker.old/x and /home/maker-2/y", "/home/maker.old/x and /home/maker-2/y")] // other folders
    [InlineData("/home/makerx", "/home/makerx")]
    public void The_home_folder_is_found_before_punctuation_but_never_in_a_longer_name(string text, string expected) =>
        Assert.Equal(expected, ProblemReport.Private(text, "/home/maker", ignoreCase: false));

    [Theory]
    [InlineData(@"C:/Users/maker/AppData/x.log", "~/AppData/x.log")] // Windows' home with forward slashes
    [InlineData(@"{""path"":""C:\\Users\\maker\\parts\\a.stl""}", @"{""path"":""~\\parts\\a.stl""}")] // as JSON escapes it
    [InlineData(@"c:\users\MAKER\x", @"~\x")] // case ignored where the disk ignores it
    public void Windows_homes_are_found_with_either_separator_escaped_or_not_and_in_any_case(string text, string expected) =>
        Assert.Equal(expected, ProblemReport.Private(text, @"C:\Users\maker", ignoreCase: true));

    [Fact]
    public void A_macs_home_in_another_case_is_found_where_case_is_ignored_and_only_there()
    {
        Assert.Equal("~/x", ProblemReport.Private("/users/MAKER/x", "/Users/maker", ignoreCase: true));
        Assert.Equal("/users/MAKER/x", ProblemReport.Private("/users/MAKER/x", "/Users/maker", ignoreCase: false));
    }

    // ----- The mail

    private static (string Subject, string Body) Read(Uri mail)
    {
        Assert.Equal("mailto", mail.Scheme);
        var link = mail.OriginalString;
        Assert.StartsWith($"mailto:{ProblemReport.Address}?subject=", link, StringComparison.Ordinal);
        var query = link[(link.IndexOf('?', StringComparison.Ordinal) + 1)..].Split('&');
        string Part(string name) => Uri.UnescapeDataString(query.Single(p => p.StartsWith(name + "=", StringComparison.Ordinal))[(name.Length + 1)..]);
        return (Part("subject"), Part("body"));
    }

    [Fact]
    public void The_mail_is_to_Swarf_with_its_subject_and_body_filled_in_and_names_the_zip_not_its_place()
    {
        var report = Report();
        var mail = report.Mail(includeDocument: true, downloaded: false);
        Assert.True(mail.OriginalString.Length <= ProblemReport.MailLimit);
        Assert.DoesNotContain(" ", mail.OriginalString, StringComparison.Ordinal); // every space encoded, as %20 (never +, which a mail program shows)
        var (subject, body) = Read(mail);
        Assert.Equal("A problem in Swarf 0.2.0 (0123456)", subject);
        Assert.Contains("swarf-report-2026-12-04-101112.zip", body, StringComparison.Ordinal);
        Assert.Contains("which Swarf tried to open", body, StringComparison.Ordinal);
        Assert.Contains("What I did, one step a line:", body, StringComparison.Ordinal);
        Assert.Contains("What I expected:", body, StringComparison.Ordinal);
        Assert.Contains("What happened instead:", body, StringComparison.Ordinal);
        Assert.Contains("Swarf 0.2.0 (0123456) on Kerf 0.10.0-offline.14, the desktop app", body, StringComparison.Ordinal);
        Assert.Contains("\r\n", body, StringComparison.Ordinal); // a mail link's lines end CRLF
        Assert.DoesNotContain("left my document out", body, StringComparison.Ordinal);
        Assert.DoesNotContain("/home/maker", body, StringComparison.Ordinal);

        var (_, downloaded) = Read(report.Mail(includeDocument: false, downloaded: true));
        Assert.Contains("your browser has downloaded", downloaded, StringComparison.Ordinal);
        Assert.Contains("I left my document out of the zip", downloaded, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(250)]
    [InlineData(350)]
    [InlineData(450)]
    public void A_body_too_long_for_a_mail_link_is_cut_short_saying_so_and_never_fails(int limit)
    {
        var report = Report();
        Assert.True(report.Mail(true, false).OriginalString.Length > limit, "The test needs a body longer than the limit.");
        var mail = report.Mail(true, false, limit);
        Assert.True(mail.OriginalString.Length <= limit, $"{mail.OriginalString.Length} characters, over {limit}.");
        var (_, body) = Read(mail);
        Assert.EndsWith(ProblemReport.CutShort, body, StringComparison.Ordinal);
        Assert.DoesNotContain("\uFFFD", body, StringComparison.Ordinal);
        var kept = body[..^ProblemReport.CutShort.Length];
        Assert.True(report.Body(true, false).StartsWith(kept, StringComparison.Ordinal), "The body cut short isn't the start of the body.");
        Assert.True(kept.Length > 0);
        // As long as fits: one character more wouldn't.
        Assert.True(mail.OriginalString.Length > limit - 13, "Cut shorter than it needed to be.");
    }

    [Fact]
    public void A_cut_never_splits_a_character_in_two()
    {
        // A system name in a script of four-byte characters: each is a pair in .NET, twelve characters encoded.
        var facts = Facts() with { System = string.Concat(Enumerable.Repeat("𝕊", 300)) };
        var report = ProblemReport.Gather(facts, At, "box.swarf", () => "{}", [], 0, () => []);
        for (var limit = 1500; limit < 1530; limit++)
        {
            var (_, body) = Read(report.Mail(true, false, limit));
            // A lone half is encoded as the replacement character, so that is what a split would leave.
            Assert.False(body.Contains('\uFFFD', StringComparison.Ordinal), $"A half character at a limit of {limit}.");
            Assert.True(report.Body(true, false).StartsWith(body[..^ProblemReport.CutShort.Length], StringComparison.Ordinal), $"Not the body's start at {limit}.");
        }
    }

    [Fact]
    public void A_cut_never_splits_a_lines_end()
    {
        var report = Report();
        var full = report.Mail(true, false).OriginalString.Length;
        for (var limit = 220; limit < full; limit++)
        {
            var (_, body) = Read(report.Mail(true, false, limit));
            var kept = body[..^ProblemReport.CutShort.Length];
            Assert.False(kept.EndsWith('\r'), $"A line's end split at a limit of {limit}.");
        }
    }

    [Fact]
    public void The_message_to_copy_has_the_address_the_subject_and_the_whole_body()
    {
        var report = Report();
        var message = report.Message(true, false);
        Assert.StartsWith($"To: {ProblemReport.Address}\r\nSubject: {report.Subject}\r\n\r\n", message, StringComparison.Ordinal);
        Assert.EndsWith(report.Body(true, false), message, StringComparison.Ordinal);
    }

    // ----- Files the document reads and holds

    private static Core.Graphs.Node Import(Core.Values.FileValue file) =>
        Core.Graphs.Node.Create("import.mesh", Core.Operations.Registry.Default.Find("import.mesh")!.Version, ("file", new Core.Graphs.Literal(file)));

    [Theory]
    [InlineData("/Users/maker/x.stl", "~/x.stl")] // begins in the home folder
    [InlineData("../../Users/maker/x.stl", "../../Users/maker/x.stl")] // passes through it from /private/tmp: kept, or it would name nothing
    [InlineData("parts/x.stl", "parts/x.stl")]
    [InlineData("/Volumes/Work/Users/maker/x.stl", "/Volumes/Work/Users/maker/x.stl")]
    public void Only_a_path_that_begins_in_the_home_folder_has_it_written_as_a_tilde(string path, string written)
    {
        var held = Core.Imports.ImportFiles.Embedded("held.stl", Encoding.ASCII.GetBytes("solid a\nendsolid a\n"));
        var file = new Core.Values.FileValue("x.stl", held.Hash, 10) { Path = path };
        var report = ProblemReport.Gather(Facts("/Users/maker"), At, "box.swarf", Core.Graphs.Graph.Of(Import(file)), Core.Operations.Registry.Default, () => []);
        Assert.Equal([written], report.Paths);
        Assert.Contains($"\"{written}\"", Unzipped(report.Zip(true))["box.swarf"], StringComparison.Ordinal);
    }

    [Fact]
    public void Files_kept_by_path_are_said_with_their_paths_as_written_and_embedded_ones_go_in_with_the_document()
    {
        var bytes = Encoding.ASCII.GetBytes("solid a\nendsolid a\n");
        var embedded = Core.Imports.ImportFiles.Embedded("held.stl", bytes);
        var outside = new Core.Values.FileValue("client.stl", embedded.Hash, 10) { Path = "/home/maker/Clients/acme/client.stl" };
        var beside = new Core.Values.FileValue("motor.stl", embedded.Hash, 10) { Path = "parts/motor.stl" };
        var graph = Core.Graphs.Graph.Of(Import(embedded), Import(outside), Import(beside));

        var report = ProblemReport.Gather(Facts(), At, "box.swarf", graph, Core.Operations.Registry.Default, () => []);
        Assert.Equal(1, report.Embedded);
        Assert.Equal(["~/Clients/acme/client.stl", "parts/motor.stl"], report.Paths);
        var document = Unzipped(report.Zip(true))["box.swarf"];
        Assert.Contains("~/Clients/acme/client.stl", document, StringComparison.Ordinal);
        Assert.DoesNotContain("/home/maker", document, StringComparison.Ordinal);
        Assert.Contains("parts/motor.stl", document, StringComparison.Ordinal);
        // The embedded file is in the document as it was: its bytes still match its hash, so it opens.
        var opened = Core.Files.GraphFile.Read(Encoding.UTF8.GetBytes(document));
        Assert.Single(Core.Imports.ImportFiles.Files(opened), f => f.File.IsEmbedded);

        var none = ProblemReport.Gather(Facts(), At, "box.swarf", Core.Graphs.Graph.Of(Import(embedded)), Core.Operations.Registry.Default, () => []);
        Assert.Empty(none.Paths);
        Assert.Equal(1, none.Embedded);
    }

    // ----- Each system's programs

    [Fact]
    public void The_folder_is_shown_by_each_systems_own_file_manager()
    {
        var mac = ReportLaunches.Folder(OSPlatform.OSX, "/Users/maker/Library/Swarf/reports/r.zip");
        Assert.Equal("open", mac.File);
        Assert.Equal(["-R", "/Users/maker/Library/Swarf/reports/r.zip"], mac.Arguments);
        Assert.True(mac.ExitCounts);

        var windows = ReportLaunches.Folder(OSPlatform.Windows, @"C:\Users\maker\AppData\Roaming\Swarf\reports\r.zip");
        Assert.Equal("explorer.exe", windows.File);
        Assert.Equal(@"/select,""C:\Users\maker\AppData\Roaming\Swarf\reports\r.zip""", windows.Raw);
        Assert.False(windows.ExitCounts); // Explorer exits 1 even when it worked

        var zip = Path.Combine("/home/maker/.config/Swarf/reports", "r.zip");
        var linux = ReportLaunches.Folder(OSPlatform.Linux, zip);
        Assert.Equal(("xdg-open", Path.GetDirectoryName(zip), true), (linux.File, Assert.Single(linux.Arguments), linux.ExitCounts));
    }

    [Fact]
    public void The_mail_link_is_opened_by_each_systems_own_way()
    {
        var mail = Report().Mail(true, false);
        var mac = ReportLaunches.Mail(OSPlatform.OSX, mail);
        Assert.Equal(("open", mail.OriginalString), (mac.File, Assert.Single(mac.Arguments)));
        var windows = ReportLaunches.Mail(OSPlatform.Windows, mail);
        Assert.True(windows.Shell);
        Assert.Equal(mail.OriginalString, windows.File);
        var linux = ReportLaunches.Mail(OSPlatform.Linux, mail);
        Assert.Equal(("xdg-open", mail.OriginalString), (linux.File, Assert.Single(linux.Arguments)));
        // The link a program is given is the one made, no longer: the shell's limit holds.
        Assert.True(mail.OriginalString.Length <= ProblemReport.MailLimit);
    }

    internal sealed class Programs(bool works = true) : IPrograms
    {
        public List<Launch> Asked { get; } = [];

        public Task<bool> RunAsync(Launch launch)
        {
            Asked.Add(launch);
            return Task.FromResult(works);
        }
    }

    [Theory]
    [InlineData("osx")]
    [InlineData("windows")]
    [InlineData("linux")]
    public async Task The_desktops_outlet_writes_into_Swarfs_own_folder_and_asks_the_systems_programs(string system)
    {
        var platform = OSPlatform.Create(system.ToUpperInvariant());
        var programs = new Programs();
        var outlet = new FileReportOutlet(_folder, programs, platform);
        var report = Report();
        var where = await outlet.PutAsync(report.ZipName, report.Zip(true));
        Assert.Equal(Path.Combine(_folder, "reports", report.ZipName), where);
        Assert.Equal(report.Zip(true), await File.ReadAllBytesAsync(where, TestContext.Current.CancellationToken));
        Assert.False(outlet.Downloads);

        Assert.True(await outlet.OpenMailAsync(report.Mail(true, false)));
        Assert.True(await outlet.ShowAsync(where));
        Assert.Equal([ReportLaunches.Mail(platform, report.Mail(true, false)).File, ReportLaunches.Folder(platform, where).File], programs.Asked.Select(l => l.File));
        Assert.False(await new FileReportOutlet(_folder, new Programs(works: false), platform).OpenMailAsync(report.Mail(true, false)));
    }

    [Fact]
    public async Task A_zip_that_fails_halfway_leaves_nothing_behind_under_any_name()
    {
        // A writer that writes half the zip and then finds the disk full.
        var outlet = new FileReportOutlet(_folder, new Programs(), OSPlatform.Linux, async (path, bytes) =>
        {
            await File.WriteAllBytesAsync(path, bytes[..(bytes.Length / 2)], TestContext.Current.CancellationToken);
            throw new IOException("The test's disk is full.");
        });
        var report = Report();
        await Assert.ThrowsAsync<IOException>(() => outlet.PutAsync(report.ZipName, report.Zip(true)));
        Assert.Empty(Directory.GetFiles(outlet.Folder));

        // And one that works leaves only the zip, under its own name.
        var works = new FileReportOutlet(_folder, new Programs(), OSPlatform.Linux);
        var where = await works.PutAsync(report.ZipName, report.Zip(true));
        Assert.Equal([where], Directory.GetFiles(works.Folder));
        Assert.Equal(works.Folder, works.Keeps);
    }

    // ----- The log as Swarf keeps it

    [Fact]
    public void The_file_log_is_read_as_kept_the_older_first_and_the_browsers_is_this_runs()
    {
        var log = new FileFaultLog(_folder);
        Assert.Empty(log.Read());
        Assert.True(log.Write("first\n"));
        Assert.Equal([("faults.log", "first\n")], log.Read());
        File.WriteAllText(Path.Combine(_folder, "faults.old.log"), "older\n");
        Assert.Equal([("faults.old.log", "older\n"), ("faults.log", "first\n")], log.Read());

        var console = new ConsoleFaultLog();
        Assert.Empty(console.Read());
        console.Write("a\n");
        console.Write("b\n");

        Assert.Equal([("faults.log", "a\nb\n")], console.Read());
    }

    // ----- A fault, against a refusal

    private static global::Kerf.Diagnostic Error(string code, string words) => global::Kerf.Diagnostic.Error(new global::Kerf.DiagnosticCode(code), words);

    [Fact]
    public void A_fault_is_Swarfs_own_or_a_bug_in_Kerf_and_a_refusal_is_neither()
    {
        // Swarf's own.
        Assert.True(FaultCodes.Of(new ErrorValue(FaultCodes.OperationFailed, "Fillet failed in a way Swarf doesn't expect.")));
        Assert.True(FaultCodes.Of(new ErrorValue(FaultCodes.EvaluatorFailed, "Swarf couldn't work this out.")));
        Assert.True(FaultCodes.Of(new ErrorValue(FaultCodes.Internal, "A sketch's nodes are worked out with their sketch.")));
        // A bug in Kerf: the fault itself, and a failure of the size asked that went on to meet one.
        Assert.True(FaultCodes.Of(ErrorValue.From([Error(KerfFaults.Fault, "Kerf's engine met a null reference.")])));
        Assert.True(FaultCodes.Of(ErrorValue.From([Error("modeling.fillet-failed", "Too large."), Error("modeling.fillet-interrupted", "Interrupted."), Error(KerfFaults.Fault, "A bug.")])));
        var interrupted = new Refused("swarf.no-fit", "Nothing fits.") { Diagnostics = [Error(KerfFaults.Interrupted, "While…"), Error(KerfFaults.Fault, "A bug.")] };
        Assert.True(FaultCodes.Of(ErrorValue.Of(interrupted)));
        Assert.True(FaultCodes.Of(new Notice(KerfFaults.Interrupted, "What this checks isn't known.") { Grave = true }));

        // A bug in Kerf said in Swarf's words: a mesh's solid Kerf made invalid (C28), on the node and in a STEP's refusal.
        var invalid = Kerf.Swarf.Core.Imports.MeshSolids.Make(
            global::Kerf.Result<System.Collections.Immutable.ImmutableArray<global::Kerf.Meshing.MeshSolid>>.Failure([global::Kerf.Diagnostic.Error(global::Kerf.DiagnosticCode.InvalidResult, "The solid isn't valid.")]),
            "the mesh \"lid\" (lid.stl)", "Cut").Findings.Single(f => f.Error);
        Assert.Equal(FaultCodes.MeshSolidWrong, invalid.Code);
        Assert.Contains("a fault in Kerf", invalid.Words, StringComparison.Ordinal);
        Assert.True(FaultCodes.Of(new ErrorValue(invalid.Code, invalid.Words) { Try = invalid.Try }));
        Assert.Equal(FaultCodes.MeshSolidWrong, FaultCodes.In($"Node 1 (lid) can't be written as STEP. {invalid.Words} ({invalid.Code})"));
        // Data Kerf can't hold is the file's to fix, not a fault.
        Assert.False(FaultCodes.Of(new ErrorValue("swarf.mesh-unreadable", "Kerf can't hold its triangles.")));

        // Refusals: Kerf's and Swarf's, which are the model's to fix.
        Assert.False(FaultCodes.Of(ErrorValue.From([Error("modeling.fillet-failed", "Kerf refused: the fillet is larger than the edge.")])));
        Assert.False(FaultCodes.Of(ErrorValue.Of(new Refused("swarf.point-undecided", "Kerf couldn't place the point inside or outside."))));
        Assert.False(FaultCodes.Of(new ErrorValue("swarf.measure-failed", "Kerf couldn't measure this.")));
        Assert.False(FaultCodes.Of(new Notice("modeling.taper", "The taper is approximate.")));
        // A "not run" is its cause's: the fault is offered there, even where it carries Kerf's codes of a bug.
        Assert.False(FaultCodes.Of(ErrorValue.NotRun("shape", new ErrorValue(FaultCodes.OperationFailed, "Failed."))));
        Assert.False(FaultCodes.Of(ErrorValue.NotRun("shape", null) with { KerfCodes = [KerfFaults.Fault] }));

        // A fault said as words carries its code in brackets; a refusal's code isn't one.
        Assert.Equal(FaultCodes.MoveStuck, FaultCodes.In($"block couldn't be carried there. This is a fault in Swarf; please report it. ({FaultCodes.MoveStuck})"));
        Assert.Equal(KerfFaults.Fault, FaultCodes.In("Kerf met a bug (kerf.engine-fault)"));
        Assert.Null(FaultCodes.In("The fillet is larger than the edge. (modeling.fillet-failed)"));
        Assert.Null(FaultCodes.In("No code here (just words)."));
    }
}
