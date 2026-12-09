using System.IO.Compression;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using static Kerf.Swarf.App.Tests.FocusKeysUiTests;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Report a problem in the app (C23, the owner's rulings of 1 and 2 December 2026), every step headless: the entry in the
/// palette's Help, About, under the banner's fault and under a node's fault, never under a refusal; the preview of what
/// the zip holds, the log in full and the document's tick; nothing written until the maker goes on; then the zip, the
/// mail and the folder through an outlet of the test's own, so no program or window opens; and each failure said loudly,
/// with the address and the zip's place to copy. By keys alone too.
/// </summary>
public sealed class ReportAProblemUiTests
{
    /// <summary>An outlet that records what it's asked, and fails where told to.</summary>
    private sealed class Outlet(bool downloads = false, bool mails = true, bool shows = true, bool writes = true) : IReportOutlet
    {
        public bool Downloads => downloads;

        public string? Keeps => downloads ? null : "/reports";

        public List<(string Name, byte[] Zip)> Put { get; } = [];

        public List<Uri> Mailed { get; } = [];

        public List<string> Shown { get; } = [];

        public Task<string> PutAsync(string name, byte[] zip)
        {
            if (!writes)
            {
                throw new IOException("The test's disk is full.");
            }

            Put.Add((name, zip));
            return Task.FromResult(downloads ? name : $"/reports/{name}");
        }

        public Task<bool> OpenMailAsync(Uri mail)
        {
            Mailed.Add(mail);
            return Task.FromResult(mails);
        }

        public Task<bool> ShowAsync(string path)
        {
            Shown.Add(path);
            return Task.FromResult(shows);
        }
    }

    private sealed class Log(string text) : IFaultLog
    {
        public string Where => "in the test's log";

        public bool Write(string entry) => true;

        public void MarkEnded()
        {
        }

        public bool TakeEnded() => false;

        public IReadOnlyList<(string Name, string Text)> Read() => text.Length == 0 ? [] : [("faults.log", text)];
    }

    private const string LogText = "2026-12-04 10:00:00Z  Swarf 0.2.0\nDuring: a command (nothing was changed)\nSystem.InvalidOperationException: a test's fault\n\n";

    private static Node N(Registry registry, string op, params (string, Argument)[] a) => Node.Create(op, registry.Find(op)!.Version, a);

    // Operations of the test's own: one that meets a bug in Kerf, one that Swarf refuses, one whose code throws (a fault in
    // Swarf's, or Kerf's, the evaluator can't tell, so it asks for a report), and one that warns of a check that met a bug.
    private static readonly Registry Registry = new(BuiltIn.All.Concat(new[]
    {
        Test("test.kerf-bug", _ => ErrorValue.From([global::Kerf.Diagnostic.Error(new global::Kerf.DiagnosticCode(KerfFaults.Fault), "Kerf's engine met a null reference.")])),
        Test("test.refused", _ => throw new Refused("swarf.too-large", "Kerf refused: the fillet is larger than the edge.")),
        Test("test.throws", _ => throw new InvalidOperationException("a test's fault in an operation")),
        Test("test.grave", _ => new NumberValue(1, Dimension.None)
        {
            Warnings = [new Notice(KerfFaults.Interrupted, "A check met a bug in Kerf, so what it checks isn't known.") { Grave = true }],
        }),
    }));

    private static Operation Test(string id, Func<Inputs, Value> evaluate) => new()
    {
        Id = id, DisplayName = id, Category = "Test", NameStem = id[5..],
        Parameters = [],
        Output = ValueKind.Number,
        Chain = Chain.None,
        Export = _ => throw new InvalidOperationException("A test's operation isn't exported."),
        Evaluate = evaluate,
    };

    private static async Task<(Window Window, MainView View)> Open(Outlet? outlet = null, string log = LogText, string? file = "box.swarf", bool empty = false)
    {
        var view = new MainView(new AppStore(OnUi.Post(), Registry), new FakeFiles())
        {
            ReportOutlet = outlet, ReportClock = () => ReportAProblemTests.At, ReportFacts = () => ReportAProblemTests.Facts(),
        };
        view.UsePreferences(new MemoryPreferences());
        view.UseFaultLog(new Log(log));
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        if (!empty)
        {
            var box = N(Registry, "part.box").WithName("block");
            view.Store.Dispatch(_ => Commands.Opened(Graph.Of(box), file ?? "Untitled") with { FileName = file });
        }

        await Settle(window, view);
        return (window, view);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static bool Showing(MainView view, string name) => view.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    private static Dictionary<string, string> Unzipped(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(e => e.FullName, e => new StreamReader(e.Open()).ReadToEnd(), StringComparer.Ordinal);
    }

    private static async Task Preview(Window window, MainView view)
    {
        var item = view.PaletteCommands().Single(i => i.Command == "help.report");
        Assert.Equal("Report a problem…", item.Title);
        Assert.Equal("Help", item.Detail);
        item.Run();
        await Settle(window, view);
        Assert.StartsWith("Report a problem: this is what the zip will hold. Nothing is sent", Banners(view), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task The_preview_shows_what_the_zip_holds_the_log_in_full_and_writes_nothing_until_the_maker_goes_on()
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet);
        await Preview(window, view);

        var document = Find<CheckBox>(view, "ReportDocument");
        Assert.True(document.IsChecked);
        Assert.Contains("box.swarf", AutomationProperties.GetName(document), StringComparison.Ordinal);
        Assert.Equal(LogText, Find<TextBox>(view, "ReportLog.faults.log").Text);
        Assert.True(Find<TextBox>(view, "ReportLog.faults.log").IsReadOnly);
        Assert.Contains("Kerf 0.10.0-offline.14", Find<SelectableTextBlock>(view, "ReportVersions").Text, StringComparison.Ordinal);
        Assert.Empty(outlet.Put);
        Assert.Empty(outlet.Mailed);

        // Cancel: nothing made.
        Click(Find<Button>(view, "ReportCancel"));
        await Settle(window, view);
        Assert.Equal("", Banners(view));
        Assert.Empty(outlet.Put);
        Assert.Empty(outlet.Mailed);
        Assert.Empty(outlet.Shown);
        window.Close();
    }

    // Whether the banner's words are in the error colour: their foreground is the theme's error brush.
    private static bool InErrorColour(MainView view)
    {
        var text = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText" && t.IsEffectivelyVisible);
        return view.TryFindResource(Kerf.Swarf.Theme.Tokens.Error, view.ActualThemeVariant, out var error) && Equals(text.Foreground, error);
    }

    [AvaloniaFact]
    public async Task Going_on_makes_the_zip_opens_the_mail_and_the_folder_and_says_nothing_was_sent()
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet);
        await Preview(window, view);
        Click(Find<Button>(view, "ReportGo"));
        await Settle(window, view);

        var (name, zip) = Assert.Single(outlet.Put);
        Assert.Equal("swarf-report-2026-12-04-101112.zip", name);
        var files = Unzipped(zip);
        Assert.Equal(["box.swarf", "faults.log", "versions.txt"], files.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("part.box", files["box.swarf"], StringComparison.Ordinal); // the graph as it stands
        Assert.Equal(LogText, files["faults.log"]);
        var mail = Assert.Single(outlet.Mailed);
        Assert.StartsWith($"mailto:{ProblemReport.Address}?subject=", mail.OriginalString, StringComparison.Ordinal);
        Assert.Equal([$"/reports/{name}"], outlet.Shown);

        var said = Banners(view);
        Assert.Contains($"The zip is /reports/{name}.", said, StringComparison.Ordinal);
        Assert.Contains("Nothing has been sent.", said, StringComparison.Ordinal);
        // Swarf can't know a message appeared: said as what it asked for, and the address and the message are always there to copy.
        Assert.Contains("Swarf asked your mail program to open a message", said, StringComparison.Ordinal);
        Assert.Contains("If none appeared", said, StringComparison.Ordinal);
        Assert.True(Showing(view, "ReportCopyAddress"));
        Assert.True(Showing(view, "ReportCopyZip"));
        Assert.True(Showing(view, "ReportCopyMessage"));
        Assert.False(InErrorColour(view), "All went as asked, yet it was said in the error colour.");
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_document_unticked_is_left_out_and_the_mail_asks_for_a_smaller_graph()
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet);
        await Preview(window, view);
        Find<CheckBox>(view, "ReportDocument").IsChecked = false;
        Click(Find<Button>(view, "ReportGo"));
        await Settle(window, view);

        var files = Unzipped(Assert.Single(outlet.Put).Zip);
        Assert.Equal(["faults.log", "versions.txt"], files.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("left out by the maker", files["versions.txt"], StringComparison.Ordinal);
        Assert.Contains("I left my document out", Uri.UnescapeDataString(Assert.Single(outlet.Mailed).OriginalString), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_document_never_saved_goes_in_as_untitled()
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet, file: null);
        await Preview(window, view);
        Assert.Contains("untitled.swarf", AutomationProperties.GetName(Find<CheckBox>(view, "ReportDocument")), StringComparison.Ordinal);
        Click(Find<Button>(view, "ReportGo"));
        await Settle(window, view);
        Assert.Contains("untitled.swarf", Unzipped(Assert.Single(outlet.Put).Zip).Keys);
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_nothing_open_and_the_log_empty_it_says_so_and_still_makes_the_versions()
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet, log: "", empty: true);
        await Preview(window, view);
        Assert.False(Showing(view, "ReportDocument"));
        Assert.True(Showing(view, "ReportNoDocument"));
        Assert.True(Showing(view, "ReportLogEmpty"));
        Assert.False(Showing(view, "ReportLog.faults.log"));
        Click(Find<Button>(view, "ReportGo"));
        await Settle(window, view);
        Assert.Equal(["versions.txt"], Unzipped(Assert.Single(outlet.Put).Zip).Keys);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_large_log_is_shown_whole()
    {
        var large = string.Concat(Enumerable.Repeat(LogText, 8000)); // about a megabyte, the most one file holds before it's moved aside
        Assert.True(large.Length > 900_000);
        var (window, view) = await Open(new Outlet(), log: large);
        await Preview(window, view);
        Assert.Equal(large, Find<TextBox>(view, "ReportLog.faults.log").Text);
        Click(Find<Button>(view, "ReportCancel"));
        await Settle(window, view);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_the_browser_the_zip_is_downloaded_and_no_folder_is_opened()
    {
        var outlet = new Outlet(downloads: true);
        var (window, view) = await Open(outlet);
        await Preview(window, view);
        Assert.Contains("downloads the zip", Banners(view), StringComparison.Ordinal);
        var go = Find<Button>(view, "ReportGo");
        Assert.Equal(MainView.ReportGoBrowser, go.Content);
        Click(go);
        await Settle(window, view);

        Assert.Single(outlet.Put);
        Assert.Empty(outlet.Shown);
        Assert.Contains("your browser has downloaded", Uri.UnescapeDataString(Assert.Single(outlet.Mailed).OriginalString), StringComparison.Ordinal);
        Assert.Contains("Your browser was asked to download the zip", Banners(view), StringComparison.Ordinal);
        Assert.Contains("If it isn't in your downloads", Banners(view), StringComparison.Ordinal);
        Assert.False(Showing(view, "ReportCopyZip"));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("mail")]
    [InlineData("folder")]
    [InlineData("write")]
    [InlineData("no outlet")]
    public async Task A_step_that_fails_is_said_loudly_with_the_address_and_the_zips_place_to_copy(string fails)
    {
        var outlet = fails switch
        {
            "mail" => new Outlet(mails: false),
            "folder" => new Outlet(shows: false),
            "write" => new Outlet(writes: false),
            _ => null,
        };
        var (window, view) = await Open(outlet);
        await Preview(window, view);
        Click(Find<Button>(view, "ReportGo"));
        await Settle(window, view);

        var said = Banners(view);
        Assert.Contains(ProblemReport.Address, said, StringComparison.Ordinal);
        Assert.True(Showing(view, "ReportCopyAddress"));
        Assert.True(Showing(view, "ReportCopyMessage"));
        switch (fails)
        {
            case "mail":
                Assert.Contains("Your mail program couldn't be asked", said, StringComparison.Ordinal);
                Assert.Contains("The zip is /reports/", said, StringComparison.Ordinal);
                Assert.True(Showing(view, "ReportCopyZip"));
                break;
            case "folder":
                Assert.Contains("Its folder couldn't be opened", said, StringComparison.Ordinal);
                Assert.True(InErrorColour(view), "The folder's failure wasn't said in the error colour.");
                Assert.True(Showing(view, "ReportCopyZip"));
                break;
            case "write":
                Assert.Contains("couldn't be written", said, StringComparison.Ordinal);
                Assert.Contains("in the test's log", said, StringComparison.Ordinal);
                Assert.DoesNotContain("The test's disk is full", said, StringComparison.Ordinal); // no exception's words
                Assert.Empty(outlet!.Mailed); // nothing to attach, so no mail
                break;
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task By_keys_alone_Tab_reaches_the_tick_then_the_answers_and_Esc_cancels()
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet);
        await Preview(window, view);

        // The first Tab goes to the question's first answer, the document's tick (C26).
        await Press(window, view, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab);
        Assert.Same(Find<CheckBox>(view, "ReportDocument"), Focused(window));
        await Press(window, view, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
        Assert.False(Find<CheckBox>(view, "ReportDocument").IsChecked);
        // Then on through the log, which reads by keys, to the answers.
        var stops = new List<string?>();
        for (var i = 0; i < 12 && Focused(window) is not Button { Name: "ReportCancel" }; i++)
        {
            await Press(window, view, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab);
            stops.Add((Focused(window) as Control)?.Name);
        }

        Assert.Contains("ReportLog.faults.log", stops);
        Assert.Contains("ReportGo", stops);
        Assert.Contains("ReportCancel", stops);
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal("", Banners(view));
        Assert.Empty(outlet.Put);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_the_preview_shows_is_byte_for_byte_what_the_zip_holds_ticked_or_not(bool ticked)
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet, log: LogText + "at /home/maker/models/x.swarf\n");
        await Preview(window, view);
        // Untick and tick again where it's left ticked, so the preview has been made again on the tick both ways.
        Find<CheckBox>(view, "ReportDocument").IsChecked = false;
        Find<CheckBox>(view, "ReportDocument").IsChecked = ticked;
        await Settle(window, view);
        var versions = Find<SelectableTextBlock>(view, "ReportVersions").Text;
        var log = Find<TextBox>(view, "ReportLog.faults.log").Text;
        var listed = Find<SelectableTextBlock>(view, "ReportFiles").Text!;
        Click(Find<Button>(view, "ReportGo"));
        await Settle(window, view);

        var files = Unzipped(Assert.Single(outlet.Put).Zip);
        Assert.Equal(files["versions.txt"], versions);
        Assert.Equal(files["faults.log"], log);
        Assert.DoesNotContain("/home/maker", log, StringComparison.Ordinal);
        foreach (var name in files.Keys)
        {
            Assert.Contains(name + " (", listed, StringComparison.Ordinal);
        }

        Assert.Equal(ticked, files.ContainsKey("box.swarf"));
        Assert.Equal(ticked, listed.Contains("box.swarf", StringComparison.Ordinal));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("path")]
    [InlineData("embedded")]
    public async Task Files_by_path_are_said_with_their_paths_and_embedded_ones_as_going_in(string kept)
    {
        var (window, view) = await Open(new Outlet(), empty: true);
        var held = Core.Imports.ImportFiles.Embedded("held.stl", System.Text.Encoding.ASCII.GetBytes("solid a\nendsolid a\n"));
        var file = kept == "path" ? new FileValue("client.stl", held.Hash, 10) { Path = "/home/maker/Clients/acme/client.stl" } : held;
        var node = N(Registry, "import.mesh", ("file", new Literal(file)));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(node), "files.swarf") with { FileName = "files.swarf" });
        await Settle(window, view);
        await Preview(window, view);

        Assert.Equal(kept == "path", Showing(view, "ReportReads"));
        Assert.Equal(kept == "path", Showing(view, "ReportPaths"));
        Assert.Equal(kept == "embedded", Showing(view, "ReportEmbedded"));
        if (kept == "path")
        {
            Assert.Equal("~/Clients/acme/client.stl", Find<SelectableTextBlock>(view, "ReportPaths").Text);
        }
        else
        {
            Assert.Contains("goes with it", Find<SelectableTextBlock>(view, "ReportEmbedded").Text, StringComparison.Ordinal);
        }

        Click(Find<Button>(view, "ReportCancel"));
        await Settle(window, view);
        window.Close();
    }

    /// <summary>An outlet whose write waits until the test lets it go, to see what is said meanwhile.</summary>
    private sealed class SlowOutlet : IReportOutlet
    {
        public TaskCompletionSource Go { get; } = new();

        public int Puts { get; private set; }

        public bool Downloads => false;

        public string? Keeps => "/reports";

        public async Task<string> PutAsync(string name, byte[] zip)
        {
            Puts++;
            await Go.Task;
            return $"/reports/{name}";
        }

        public Task<bool> OpenMailAsync(Uri mail) => Task.FromResult(true);

        public Task<bool> ShowAsync(string path) => Task.FromResult(true);
    }

    [AvaloniaFact]
    public async Task While_a_zip_is_made_progress_is_said_and_no_second_report_begins()
    {
        var outlet = new SlowOutlet();
        var view = new MainView(new AppStore(OnUi.Post(), Registry), new FakeFiles())
        {
            ReportOutlet = outlet, ReportClock = () => ReportAProblemTests.At, ReportFacts = () => ReportAProblemTests.Facts(),
        };
        view.UsePreferences(new MemoryPreferences());
        view.UseFaultLog(new Log(LogText));
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await Settle(window, view);
        await Preview(window, view);
        Click(Find<Button>(view, "ReportGo"));
        await Settle(window, view);
        Assert.Contains("Making the report's zip", Banners(view), StringComparison.Ordinal);

        view.ReportAProblem();
        await Settle(window, view);
        Assert.Contains("A report is being made already", Banners(view), StringComparison.Ordinal);
        Assert.False(Showing(view, "ReportGo"));

        outlet.Go.SetResult();
        await Settle(window, view);
        Assert.Contains("Nothing has been sent.", Banners(view), StringComparison.Ordinal);
        Assert.Equal(1, outlet.Puts);
        // Done: a report can be begun again.
        view.ReportAProblem();
        await Settle(window, view);
        Assert.True(Showing(view, "ReportGo"));
        Click(Find<Button>(view, "ReportCancel"));
        await Settle(window, view);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("swarf.move-stuck", true)]
    [InlineData("swarf.unsaveable-change", true)]
    [InlineData("swarf.mesh-inverted", true)]
    [InlineData("kerf.engine-fault", true)]
    [InlineData("modeling.fillet-failed", false)]
    [InlineData("swarf.editable-changed", false)]
    public async Task A_fault_said_as_words_offers_it_by_its_code_and_a_refusal_doesnt(string code, bool offered)
    {
        var (window, view) = await Open(new Outlet());
        view.ShowMessage($"Something went wrong, as a test says. ({code})");
        await Settle(window, view);
        Assert.Equal(offered, Showing(view, "BannerReport"));
        if (offered)
        {
            Click(Find<Button>(view, "BannerReport"));
            await Settle(window, view);
            Assert.StartsWith("Report a problem:", Banners(view), StringComparison.Ordinal);
            Click(Find<Button>(view, "ReportCancel"));
            await Settle(window, view);
        }

        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("test.kerf-bug", true)]
    [InlineData("test.throws", true)]
    [InlineData("test.grave", true)]
    [InlineData("test.refused", false)]
    public async Task The_problems_list_offers_it_on_a_faults_row_and_never_on_a_refusals(string op, bool offered)
    {
        var (window, view) = await Open(new Outlet());
        var node = N(Registry, op).WithName("n");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(node), "faults.swarf"));
        await Settle(window, view);
        var list = Problems.Of(view.Store.State);
        Assert.Equal(offered, Assert.Single(list.Items).Fault);
        view.Model.Problems.Toggle();
        await Settle(window, view);
        Assert.Equal(offered, Showing(view, "ProblemReport.0"));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("print", "swarf.mesh-inverted", true)]
    [InlineData("print", "swarf.print-no-bodies", false)]
    [InlineData("fit", "swarf.mesh-inverted", true)]
    [InlineData("fit", "swarf.fit-one-body", false)]
    public async Task Print_and_Fit_offer_it_under_a_fault_they_met_and_never_under_a_refusal(string panel, string code, bool offered)
    {
        var (window, view) = await Open(new Outlet());
        Control shown;
        if (panel == "print")
        {
            view.Model.Print.Failed($"The checks stopped, as a test says. ({code})");
            shown = view.Model.Print;
        }
        else
        {
            view.Model.Fit.Failed($"Check fit stopped, as a test says. ({code})");
            shown = view.Model.Fit;
        }

        await Settle(window, view);
        var name = panel == "print" ? "PrintReport" : "FitReport";
        var report = shown.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name);
        Assert.Equal(offered, report is not null);
        if (report is not null)
        {
            Click(report);
            await Settle(window, view);
            Assert.StartsWith("Report a problem:", Banners(view), StringComparison.Ordinal);
            Click(Find<Button>(view, "ReportCancel"));
            await Settle(window, view);
        }

        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("swarf")]
    [InlineData("kerf")]
    public async Task A_figure_not_measured_for_a_fault_offers_it_in_the_inspector_and_in_Measure(string whose)
    {
        var (window, view) = await Open(new Outlet());
        var box = Tree.AllNodes(view.Store.State.Graph).Single(n => n.Name == "block");
        Part apart = new Kerf.Modeling.Box(12, 34, 56);
        // The area's measure stood in for: a fault in Swarf's own code, or a bug thrown inside Kerf.
        Volumes.AreaStandIns.Add(apart, whose == "swarf" ? () => throw new InvalidOperationException("A test's fault.") : () =>
        {
            Kerf.Testing.Inside.Thrower.Null();
            return 0;
        });
        view.Store.Dispatch(s => Commands.WithResults(s, s.Graph, new Dictionary<NodeId, Value>(s.Results) { [box.Id] = new PartValue(apart) }, evaluating: false));
        view.Store.Dispatch(s => Commands.Select(s, box.Id));
        // Nothing picked: Measure measures the node's shape whole, its area among its figures.
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef>()));
        bool Shows(string name) => view.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!(Shows("Property.report") && view.GetVisualDescendants().OfType<Control>().Any(c => c.Name is { } n && n.StartsWith("Measure.", StringComparison.Ordinal) && n.EndsWith(".report", StringComparison.Ordinal))))
        {
            Assert.True(DateTime.UtcNow < deadline, "Report a problem… wasn't offered beside the figure not measured, in the inspector and Measure, within a minute: " +
                $"inspector {Shows("Property.report")}, area \"{view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "Property.Surface area")?.Text}\", " +
                $"measure {view.Model.Measures.Current?.Title ?? "none"} ({view.Model.Measures.Current?.Problem}): {string.Join("; ", view.Model.Measures.Current?.Readings.Select(r => $"{r.Label} {string.Join(" ", r.Figures.Select(f => f.Text))} fault={r.Fault}") ?? [])}");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        var said = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "Property.Surface area").Text;
        Assert.Equal(whose == "swarf" ? "not measured: a fault in Swarf" : "not measured: a bug in Kerf", said);
        window.Close();
    }

    // ----- Where the entry is

    [AvaloniaFact]
    public async Task About_and_a_fault_in_Swarf_offer_it()
    {
        var (window, view) = await Open(new Outlet());
        view.ShowAbout();
        await Settle(window, view);
        Click(Find<Button>(view, "AboutReport"));
        await Settle(window, view);
        Assert.StartsWith("Report a problem:", Banners(view), StringComparison.Ordinal);
        Click(Find<Button>(view, "ReportCancel"));
        await Settle(window, view);

        view.SayFault(new SwarfFault(new InvalidOperationException("a test's fault"), FaultDuring.Command, DateTimeOffset.UnixEpoch));
        await Settle(window, view);
        Assert.Contains("Report a problem, below", Banners(view), StringComparison.Ordinal);
        Click(Find<Button>(view, "FaultReport"));
        await Settle(window, view);
        Assert.StartsWith("Report a problem:", Banners(view), StringComparison.Ordinal);
        // Cancelled, the fault it was asked from is back, waiting to be dismissed.
        Click(Find<Button>(view, "ReportCancel"));
        await Settle(window, view);
        Assert.Contains("fault in its own code", Banners(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("test.kerf-bug", true)]
    [InlineData("test.throws", true)]
    [InlineData("test.grave", true)]
    [InlineData("test.refused", false)]
    [InlineData("part.box", false)]
    public async Task A_nodes_fault_offers_it_and_a_refusal_never_does(string op, bool offered)
    {
        var outlet = new Outlet();
        var (window, view) = await Open(outlet);
        var node = N(Registry, op).WithName("n");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(node), "faults.swarf") with { Selected = node.Id });
        await Settle(window, view);

        var report = op == "test.grave" ? "Result.graveWarning.report" : "Result.error.report";
        Assert.True(offered == Showing(view, report), $"{op}: Report a problem… {(offered ? "wasn't" : "was")} offered.");
        if (op == "test.refused")
        {
            Assert.True(Showing(view, "Result.error"), "The refusal wasn't shown at all.");
        }

        if (offered)
        {
            Click(Find<Button>(view, report));
            await Settle(window, view);
            Assert.StartsWith("Report a problem:", Banners(view), StringComparison.Ordinal);
            Click(Find<Button>(view, "ReportCancel"));
            await Settle(window, view);
        }

        window.Close();
    }
}
