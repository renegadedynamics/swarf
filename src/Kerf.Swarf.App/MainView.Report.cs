using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Report a problem (C23, the owner's rulings of 1 and 2 December 2026): gathered, shown, then the maker sends it

    /// <summary>The palette's title, which the menus, About and the buttons under faults say too.</summary>
    internal const string ReportTitle = "Report a problem…";

    /// <summary>The preview's answer that goes on, on the desktop and in the browser.</summary>
    internal const string ReportGoDesktop = "Make the zip and write the mail";

    internal const string ReportGoBrowser = "Download the zip and write the mail";

    /// <summary>Where a report goes once the maker has seen it: the head's (the desktop's folder and programs, the
    /// browser's download). Without one, the report says where to write instead.</summary>
    public IReportOutlet? ReportOutlet { get; set; }

    /// <summary>What a report says of this Swarf; the tests give their own, so nothing depends on the machine.</summary>
    internal Func<ReportFacts> ReportFacts { get; set; } = App.ReportFacts.Current;

    /// <summary>When a report is gathered; the tests give their own time.</summary>
    internal Func<DateTimeOffset> ReportClock { get; set; } = () => DateTimeOffset.UtcNow;

    // Whether a report is being made (from Go until its outcome is said): a second isn't begun meanwhile.
    private bool _reporting;

    /// <summary>
    /// Report a problem…: gathers the report (the open document as it stands, Swarf's fault log as it keeps it, and the
    /// versions) and shows the maker exactly what the zip will hold, the log in full, the document with a tick to leave it
    /// out. Nothing is written until they choose to go on.
    /// </summary>
    public void ReportAProblem()
    {
        if (_reporting)
        {
            ShowMessage("A report is being made already: its outcome is said here when it's done.", error: false, now: true);
            return;
        }

        var state = Store.State;
        // No document open: a new, empty graph never saved. One with nodes, or a file, is the document.
        var open = state.FileName is not null || state.Graph.Nodes.Count > 0 || state.Graph.Functions.Count > 0;
        ShowReport(ProblemReport.Gather(ReportFacts(), ReportClock(), state.FileName, open ? state.Graph : null, Store.Registry, FaultLog.Read));
    }

    private void ShowReport(ProblemReport report)
    {
        var downloads = ReportOutlet?.Downloads ?? OperatingSystem.IsBrowser();
        var home = report.Facts.Home;
        var stays = ReportOutlet?.Keeps is { } keeps ? $" The zip stays in {ProblemReport.Private(keeps, home)} until you delete it." : "";
        var words = downloads
            ? $"Report a problem: this is what the zip will hold. Nothing is sent: Swarf downloads the zip and asks your mail program for a message to " +
              $"{ProblemReport.Address}, and you attach the zip and send it yourself."
            : $"Report a problem: this is what the zip will hold. Nothing is sent: Swarf makes the zip, asks your mail program for a message to " +
              $"{ProblemReport.Address} and opens the zip's folder, and you attach the zip and send it yourself.{stays}";
        var heading = Ui.Text(words);
        heading.TextWrapping = TextWrapping.Wrap;
        heading.Name = "BannerText";
        var body = new StackPanel { Spacing = Tokens.SpaceS, Children = { heading } };

        SelectableTextBlock Said(string text, string name, string colour = Tokens.Text)
        {
            var line = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall, Name = name };
            return line.Token(TextBlock.ForegroundProperty, colour);
        }

        // What the zip holds, file by file, and the versions as they go in: both made again when the tick changes, so what
        // is shown is always what is written.
        var files = Said("", "ReportFiles", Tokens.Muted);
        var versions = Said("", "ReportVersions");
        CheckBox? include = null;
        void Shown()
        {
            var with = include?.IsChecked == true;
            files.Text = "The zip will hold: " + string.Join(", ", report.Files(with).Select(f => $"{f.Name} ({f.Size})")) + ".";
            versions.Text = report.Versions(with);
        }

        body.Children.Add(files);

        // The document: ticked to go in, unticked for a design the maker can't share.
        if (report.Document is { } document)
        {
            var what = $"{document.Name} ({document.Size}): {document.What}.";
            include = new CheckBox { IsChecked = true, Name = "ReportDocument", Content = new TextBlock { Text = what, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall } };
            AutomationProperties.SetName(include, $"Include the document, {document.Name}, in the zip");
            AutomationProperties.SetHelpText(include, "Untick it for a design you can't share: the message then asks for a smaller graph that shows the problem.");
            include.IsCheckedChanged += (_, _) => Shown();
            body.Children.Add(include);
            if (report.Embedded > 0)
            {
                body.Children.Add(Said(report.Embedded == 1
                    ? "It holds 1 file imported into it (an STL, say, or a picture), which goes with it: untick the document to leave that out too."
                    : $"It holds {report.Embedded} files imported into it (an STL, say, or a picture), which go with it: untick the document to leave them out too.",
                    "ReportEmbedded", Tokens.Warning));
            }

            if (report.Paths.Count > 0)
            {
                // The paths are in the document, which a path can name a client or a project in: shown as the zip's copy has them.
                body.Children.Add(Said(
                    $"It reads {(report.Paths.Count == 1 ? "1 file" : $"{report.Paths.Count} files")} by path, and these paths are in it, as written in the zip " +
                    "(paths that begin in your home folder are written with ~). The files themselves aren't in the zip: attach them too if you can share them.", "ReportReads", Tokens.Warning));
                body.Children.Add(Said(string.Join("\n", report.Paths), "ReportPaths"));
            }
        }
        else if (report.DocumentProblem is { } problem)
        {
            body.Children.Add(Said(problem, "ReportDocumentProblem", Tokens.Error));
        }
        else
        {
            body.Children.Add(Said("No document is open, so the zip holds only the log and the versions.", "ReportNoDocument"));
        }

        // The versions, in full: a few lines.
        body.Children.Add(Said($"{ProblemReport.VersionsName}: the versions of Swarf and Kerf, your system, and which app.", "ReportVersionsLabel", Tokens.Muted));
        body.Children.Add(versions);

        // The log, in full: paths in it can name a client or a project, so the maker reads it before it goes anywhere.
        if (report.LogProblem is { } unread)
        {
            body.Children.Add(Said(unread, "ReportLogProblem", Tokens.Error));
        }
        else if (report.LogEmpty)
        {
            body.Children.Add(Said("Swarf's fault log is empty: no fault has been written to it, so the zip holds no log.", "ReportLogEmpty"));
        }
        else
        {
            var mark = home is null ? "" : " Your home folder is written as ~.";
            body.Children.Add(Said($"Swarf's fault log, in full: look it over for anything you'd rather not send, such as a file's name.{mark}", "ReportLogLabel", Tokens.Muted));
            foreach (var file in report.Log)
            {
                body.Children.Add(Said($"{file.Name} ({file.Size}):", $"ReportLogName.{file.Name}", Tokens.Muted));
                // A read-only text box: it takes the focus, so the keys and a screen reader can go through it line by line,
                // and it lays out a megabyte of log as text, unwrapped.
                var log = new TextBox
                {
                    Text = file.Text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MaxHeight = 220, FontSize = Tokens.TextSmall,
                    FontFamily = new FontFamily("Menlo, Consolas, DejaVu Sans Mono, monospace"), Name = $"ReportLog.{file.Name}",
                };
                ScrollViewer.SetHorizontalScrollBarVisibility(log, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
                AutomationProperties.SetName(log, $"Swarf's fault log, {file.Name}, as it goes in the zip");
                body.Children.Add(log);
            }
        }

        Shown();
        BannerMessage? asked = null;
        var go = Ui.Button(downloads ? ReportGoBrowser : ReportGoDesktop, () =>
        {
            Dealt(asked);
            Ui.Observe(SendReportAsync(report, include?.IsChecked == true));
        }, accent: true);
        go.Name = "ReportGo";
        var cancel = Ui.Button("Cancel", () => Dealt(asked));
        cancel.Name = "ReportCancel";
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { go, cancel } });
        // Asked for by the maker just now: shown at once, Esc its Cancel, the first Tab to its first answer (C26).
        asked = Say(new BannerMessage(words, new ScrollViewer { Content = body, MaxHeight = 520 }, Waits: true, Question: true, Now: true) { Escape = () => Dealt(asked) });
    }

    /// <summary>
    /// The maker chose to go on: the zip is written (or downloaded), the mail program asked for the message, and the zip's
    /// folder shown. Neither the mail program nor the browser can say whether a message or a download appeared, so the
    /// outcome is said as what Swarf asked for, with the address and the message always to copy; each step that fails is
    /// said loudly. Progress is said meanwhile, and no second report is begun.
    /// </summary>
    internal async Task SendReportAsync(ProblemReport report, bool includeDocument)
    {
        var outlet = ReportOutlet;
        var downloads = outlet?.Downloads ?? false;
        var message = report.Message(includeDocument, downloads);
        if (outlet is null)
        {
            ShowReportOutcome($"This Swarf can't make a report's zip. Please write to {ProblemReport.Address} yourself, with your document and what happened.",
                              null, message, error: true);
            return;
        }

        _reporting = true;
        const string making = "Making the report's zip…";
        ShowMessage(making, error: false, now: true);
        try
        {
            string where;
            try
            {
                where = await outlet.PutAsync(report.ZipName, report.Zip(includeDocument));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowReportOutcome($"The report's zip couldn't be written (the disk may be full, or the folder not writable), so no zip was made and nothing sent. " +
                                  $"Please write to {ProblemReport.Address} yourself, with your document and Swarf's log, which is {FaultLog.Where}.", null, message, error: true,
                                  replacing: making);
                return;
            }

            var asked = await outlet.OpenMailAsync(report.Mail(includeDocument, downloads));
            var shown = downloads || await outlet.ShowAsync(where);
            var zip = downloads
                ? $"Your browser was asked to download the zip, {where}. If it isn't in your downloads, choose {ReportTitle} again."
                : $"The zip is {where}.";
            var mail = asked
                ? $"Swarf asked your mail program to open a message to {ProblemReport.Address}. If none appeared, copy the address and the message below " +
                  "into a mail of your own; then attach the zip, and send it when you're ready."
                : $"Your mail program couldn't be asked to open a message (perhaps none is set up), so please write to {ProblemReport.Address} yourself: " +
                  "copy the address and the message below, and attach the zip.";
            var folder = shown ? "" : " Its folder couldn't be opened: copy its place below to find it.";
            ShowReportOutcome($"{zip}{folder} {mail} Nothing has been sent.", downloads ? null : where, message, error: !asked || !shown, replacing: making);
        }
        finally
        {
            _reporting = false;
            // Whatever ended it (a fault the net says, out of the outlet), the progress isn't left saying it's still at work.
            if (_bannerShown is { Text: making } progress)
            {
                Dealt(progress);
            }

            _bannerWaiting.RemoveAll(m => m.Text == making);
        }
    }

    /// <summary>What a report came to, shown at once as the outcome of what the maker just did, with the address and the
    /// message (its subject too) always to copy, and the zip's place where it has one; where a step failed, in the error
    /// colour.</summary>
    private void ShowReportOutcome(string words, string? zip, string message, bool error, string? replacing = null)
    {
        var text = Ui.Text(words, colour: error ? Tokens.Error : Tokens.Text);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        Button Copy(string label, string what, string name)
        {
            var button = Ui.Button(label, () => Ui.Observe(CopyTextAsync(what)));
            button.Name = name;
            return button;
        }

        var copies = new WrapPanel { Name = "ReportCopies" };
        copies.Children.Add(Copy("Copy the address", ProblemReport.Address, "ReportCopyAddress"));
        copies.Children.Add(Copy("Copy the message", message, "ReportCopyMessage"));
        if (zip is not null)
        {
            copies.Children.Add(Copy("Copy the zip's place", zip, "ReportCopyZip"));
        }

        foreach (var child in copies.Children.OfType<Control>())
        {
            child.Margin = new Thickness(0, 0, Tokens.SpaceS, Tokens.SpaceS);
        }

        BannerMessage? said = null;
        var content = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () => Dealt(said), "BannerDismiss").Also(b => DockPanel.SetDock(b, Dock.Right)),
                new StackPanel { Spacing = Tokens.SpaceS, Children = { text, copies } },
            },
        };
        said = Say(new BannerMessage(words, content, Waits: true, Now: true) { Escape = () => Dealt(said), Replacing = replacing });
    }
}
