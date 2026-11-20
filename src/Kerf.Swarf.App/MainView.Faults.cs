using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Faults in Swarf's own code (C23): said in the banner, where they wait until dismissed, and written to the log

    /// <summary>How many faults one run writes to the log: enough for any report, and a fault met over and over (on every
    /// frame, say) can't fill the disk.</summary>
    internal const int FaultsLogged = 100;

    private int _faultsWritten;

    /// <summary>Where faults are written: the head's (a file in Swarf's folder on the desktop); the console otherwise.</summary>
    public IFaultLog FaultLog { get; private set; } = new ConsoleFaultLog();

    /// <summary>Writes faults to this log from now on, and says if the last run ended because of one.</summary>
    public void UseFaultLog(IFaultLog log)
    {
        FaultLog = log;
        if (log.TakeEnded())
        {
            ShowMessage(FaultWords.Ended(log.Where), error: true);
        }
    }

    /// <summary>
    /// Says a fault: in the banner, in the error colour, waiting until it's dismissed, in plain words (what became of
    /// what the maker was doing and of their model, that the fault is Swarf's, and how to report it), with the technical
    /// detail folded away under Details, to copy; and in the log.
    /// </summary>
    /// <param name="kept">For a fault outside the store: a recovery copy with every unsaved change was kept just now.</param>
    internal void SayFault(SwarfFault fault, bool kept = false)
    {
        var entry = FaultWords.Entry(fault);
        var logged = Logged(entry);
        // Past the limit the log still has the earlier ones, so it's still where the maker is pointed.
        var words = FaultWords.Said(fault.During, logged || _faultsWritten > FaultsLogged ? FaultLog.Where : null, kept);
        var text = Ui.Text(words, colour: Tokens.Error);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var detail = new SelectableTextBlock { Text = entry.TrimEnd(), TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall, Name = "FaultDetail" };
        var copy = Ui.Button("Copy the details", () => Ui.Observe(CopyTextAsync(entry)));
        copy.Name = "FaultCopy";
        copy.HorizontalAlignment = HorizontalAlignment.Left;
        var report = Ui.Button("Report a problem", () => Ui.Observe(OpenAddressAsync(AboutInfo.Issues)));
        report.Name = "FaultReport";
        report.HorizontalAlignment = HorizontalAlignment.Left;
        var details = new Expander
        {
            Header = Ui.Text("Details", Tokens.TextSmall, Tokens.Muted), Name = "FaultDetails", IsExpanded = false, HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel { Spacing = Tokens.SpaceS, Children = { detail, copy } },
        };
        BannerMessage? said = null;
        var content = new DockPanel
        {
            Children =
            {
                Ui.IconButton(Icons.X, "Dismiss", () => Dealt(said), "BannerDismiss").Also(b => DockPanel.SetDock(b, Dock.Right)),
                new StackPanel { Spacing = Tokens.SpaceS, Children = { text, report, details } },
            },
        };
        said = Say(new BannerMessage(words, content, Waits: true));
    }

    /// <summary>Writes a fault to the log without saying it: one not known to be Swarf's, nor what it interrupted (a task's
    /// exception that nothing looked at). Under the same limit as those said.</summary>
    internal void LogFault(SwarfFault fault, string note) => Logged(FaultWords.Entry(fault, note));

    private bool Logged(string entry)
    {
        var logged = _faultsWritten < FaultsLogged && FaultLog.Write(entry);
        if (_faultsWritten++ == FaultsLogged)
        {
            FaultLog.Write($"{FaultsLogged} faults were written this run: the rest aren't.\n\n");
        }

        return logged;
    }

    private async Task CopyTextAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }
}
