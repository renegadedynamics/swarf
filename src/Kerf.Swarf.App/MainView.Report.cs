using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Report a problem (C23, the owner's rulings of 1 and 2 December 2026): gathered, shown, then the maker sends it

    /// <summary>The palette's title, which the menus, About and the buttons under faults say too.</summary>
    internal const string ReportTitle = "Report a problem…";

    /// <summary>Where a report goes once the maker has seen it: the head's (the desktop's folder and programs, the
    /// browser's download). Without one, the report says where to write instead.</summary>
    public IReportOutlet? ReportOutlet { get; set; }

    /// <summary>What a report says of this Swarf; the tests give their own, so nothing depends on the machine.</summary>
    internal Func<ReportFacts> ReportFacts { get; set; } = App.ReportFacts.Current;

    /// <summary>When a report is gathered; the tests give their own time.</summary>
    internal Func<DateTimeOffset> ReportClock { get; set; } = () => DateTimeOffset.UtcNow;

    /// <summary>
    /// Report a problem…: gathers the report (the open document as it stands, Swarf's fault log as it keeps it, and the
    /// versions) and shows the maker exactly what the zip will hold, the log in full, the document with a tick to leave it
    /// out. Nothing is written until they choose to go on.
    /// </summary>
    public void ReportAProblem()
    {
        var state = Store.State;
        // No document open: a new, empty graph never saved. One with nodes, or a file, is the document.
        var open = state.FileName is not null || state.Graph.Nodes.Count > 0 || state.Graph.Functions.Count > 0;
        var registry = Store.Registry;
        var report = ProblemReport.Gather(ReportFacts(), ReportClock(), state.FileName, open ? () => GraphFile.Write(state.Graph, registry) : null,
                                          open ? ImportFiles.Files(state.Graph).Count() : 0, FaultLog.Read);
        ShowReport(report);
    }

    private void ShowReport(ProblemReport report)
    {
        var downloads = ReportOutlet?.Downloads ?? OperatingSystem.IsBrowser();
        var words = downloads
            ? $"Report a problem: this is what the zip will hold. Nothing is sent: Swarf downloads the zip and opens a message to {ProblemReport.Address} " +
              "in your mail program, and you attach the zip and send it yourself."
            : $"Report a problem: this is what the zip will hold. Nothing is sent: Swarf makes the zip, opens a message to {ProblemReport.Address} " +
              "in your mail program and the zip's folder, and you attach the zip and send it yourself.";
        var heading = Ui.Text(words);
        heading.TextWrapping = TextWrapping.Wrap;
        heading.Name = "BannerText";
        var body = new StackPanel { Spacing = Tokens.SpaceS, Children = { heading } };

        Control Said(string text, string name, string colour = Tokens.Text)
        {
            var line = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall, Name = name };
            return line.Token(TextBlock.ForegroundProperty, colour);
        }

        // The document: ticked to go in, unticked for a design the maker can't share.
        CheckBox? include = null;
        if (report.Document is { } document)
        {
            var what = $"{document.Name} ({document.Size}): {document.What}.";
            include = new CheckBox { IsChecked = true, Name = "ReportDocument", Content = new TextBlock { Text = what, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall } };
            AutomationProperties.SetName(include, $"Include the document, {document.Name}, in the zip");
            AutomationProperties.SetHelpText(include, "Untick it for a design you can't share: the message then asks for a smaller graph that shows the problem.");
            body.Children.Add(include);
            if (report.Reads > 0)
            {
                body.Children.Add(Said(report.Reads == 1
                    ? "It reads 1 file by path (an STL, say, or a picture): the file's name is in it, but the file isn't in the zip. Attach it too if you can share it."
                    : $"It reads {report.Reads} files by path (an STL, say, or a picture): their names are in it, but the files aren't in the zip. Attach them too if you can share them.",
                    "ReportReads", Tokens.Warning));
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
        body.Children.Add(Said(report.Versions(true).TrimEnd(), "ReportVersions"));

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
            var names = string.Join(" and ", report.Log.Select(f => $"{f.Name} ({f.Size})"));
            var home = report.Facts.Home is null ? "" : " Your home folder is written as ~.";
            body.Children.Add(Said($"Swarf's fault log, {names}, in full: look it over for anything you'd rather not send, such as a file's name.{home}",
                                   "ReportLogLabel", Tokens.Muted));
            // A read-only text box: it takes the focus, so the keys and a screen reader can go through it line by line,
            // and it lays out a megabyte of log as text, unwrapped, without measuring it into lines first.
            var log = new TextBox
            {
                Text = string.Join("\n", report.Log.Select(f => report.Log.Count > 1 ? $"===== {f.Name} =====\n{f.Text}" : f.Text)),
                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MaxHeight = 220, FontSize = Tokens.TextSmall,
                FontFamily = new FontFamily("Menlo, Consolas, DejaVu Sans Mono, monospace"), Name = "ReportLog",
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(log, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            AutomationProperties.SetName(log, "Swarf's fault log, as it goes in the zip");
            body.Children.Add(log);
        }

        BannerMessage? asked = null;
        var go = Ui.Button(downloads ? "Download the zip and write the mail" : "Make the zip and write the mail", () =>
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
    /// The maker chose to go on: the zip is written (or downloaded), the mail program opened on the message, and the zip's
    /// folder shown. Each step that fails is said, loudly, with what to do by hand: the address and the zip's place, to copy.
    /// </summary>
    internal async Task SendReportAsync(ProblemReport report, bool includeDocument)
    {
        var outlet = ReportOutlet;
        var downloads = outlet?.Downloads ?? false;
        var mail = report.Mail(includeDocument, downloads);
        var body = report.Body(includeDocument, downloads);
        if (outlet is null)
        {
            ShowReportOutcome($"This Swarf can't make a report's zip. Please write to {ProblemReport.Address}, with your document and what happened.",
                              null, body, error: true);
            return;
        }

        string where;
        try
        {
            where = await outlet.PutAsync(report.ZipName, report.Zip(includeDocument));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowReportOutcome($"The report's zip couldn't be written (the disk may be full, or the folder not writable), so nothing was made and nothing sent. " +
                              $"Please write to {ProblemReport.Address} yourself, with your document and Swarf's log, which is {FaultLog.Where}.", null, body, error: true);
            return;
        }

        var mailed = await outlet.OpenMailAsync(mail);
        var shown = downloads || await outlet.ShowAsync(where);
        var zip = downloads ? $"The zip, {where}, is in your browser's downloads." : $"The zip is {where}.";
        var mailWords = mailed
            ? $"Your mail program has a message to {ProblemReport.Address} ready: write under its headings, attach the zip, and send it when you're ready."
            : $"Your mail program couldn't be opened (perhaps none is set up), so please write to {ProblemReport.Address} yourself, attach the zip, " +
              "and paste the message below.";
        var folderWords = shown ? "" : " Its folder couldn't be opened: copy its place below to find it.";
        ShowReportOutcome($"{zip}{folderWords} {mailWords} Nothing has been sent.", downloads ? null : where, body, error: !mailed || !shown);
    }

    /// <summary>What a report came to, shown at once as the outcome of what the maker just did; where a step failed, in the
    /// error colour and waiting, with the address, the zip's place and the message to copy.</summary>
    private void ShowReportOutcome(string words, string? zip, string message, bool error)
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
        if (zip is not null)
        {
            copies.Children.Add(Copy("Copy the zip's place", zip, "ReportCopyZip"));
        }

        if (error)
        {
            copies.Children.Add(Copy("Copy the message", message, "ReportCopyMessage"));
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
        said = Say(new BannerMessage(words, content, Waits: true, Now: true) { Escape = () => Dealt(said) });
    }
}
