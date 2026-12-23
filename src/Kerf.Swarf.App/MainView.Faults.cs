using System.Runtime.CompilerServices;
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

    // The exceptions already in the log, so one fault is one entry however many ways it arrives: a fault in posted work
    // is said at once, and Avalonia also keeps it in the posted work's own task, which nothing looks at, so it arrives a
    // second time when the collector finalises that task (an unobserved task exception). Weak, so a fault remembered
    // keeps nothing alive.
    private readonly ConditionalWeakTable<Exception, object> _inLog = [];

    /// <summary>Where faults are written: the head's (a file in Swarf's folder on the desktop); the console otherwise.</summary>
    public IFaultLog FaultLog { get; private set; } = new ConsoleFaultLog();

    /// <summary>Writes faults to this log from now on, and says if the last run ended because of one.</summary>
    public void UseFaultLog(IFaultLog log)
    {
        FaultLog = log;
        if (log.TakeEnded())
        {
            ShowMessage(FaultWords.Ended(log.Where), error: true, action: (ReportTitle, "EndedReport", ReportAProblem));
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
        // Already written (met first as a task's exception nothing looked at): said now, and not written again.
        var logged = InLog(fault.Exception) || Logged(entry, fault.Exception);
        // Past the limit the log still has the earlier ones, so it's still where the maker is pointed.
        var words = FaultWords.Said(fault.During, logged || _faultsWritten > FaultsLogged ? FaultLog.Where : null, kept, fault.InKerf);
        var text = Ui.Text(words, colour: Tokens.Error);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var detail = new SelectableTextBlock { Text = entry.TrimEnd(), TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall, Name = "FaultDetail" };
        var copy = Ui.Button("Copy the details", () => Ui.Observe(CopyTextAsync(entry)));
        copy.Name = "FaultCopy";
        copy.HorizontalAlignment = HorizontalAlignment.Left;
        var report = Ui.Button(ReportTitle, ReportAProblem);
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
        said = Say(new BannerMessage(words, content, Waits: true) { Escape = () => Dealt(said) });
    }

    /// <summary>
    /// Writes a task's exception that nothing looked at to the log without saying it: one not known to be Swarf's, nor
    /// what it interrupted. Each exception in it is written once, and not at all if it is already in the log: a fault the
    /// net has said (posted work's, which Avalonia's own task for that work holds too), or one the store said and threw to
    /// an assistant's call. Under the same limit as those said.
    /// </summary>
    internal void LogUnobserved(AggregateException unobserved)
    {
        foreach (var exception in unobserved.Flatten().InnerExceptions)
        {
            if (!InLog(exception) && !(exception is SwarfFaultException thrown && InLog(thrown.Fault.Exception)))
            {
                Logged(FaultWords.Entry(new SwarfFault(exception, FaultDuring.Elsewhere, DateTimeOffset.UtcNow), Unobserved), exception);
            }
        }
    }

    /// <summary>The note on an unobserved task's entry in the log.</summary>
    internal const string Unobserved = "a task's exception that nothing looked at, met when it was collected; not shown";

    private bool InLog(Exception exception) => _inLog.TryGetValue(exception, out _);

    private bool Logged(string entry, Exception exception)
    {
        var logged = _faultsWritten < FaultsLogged && FaultLog.Write(entry);
        if (_faultsWritten++ == FaultsLogged)
        {
            FaultLog.Write($"{FaultsLogged} faults were written this run: the rest aren't.\n\n");
        }

        if (logged)
        {
            _inLog.AddOrUpdate(exception, exception);
        }

        return logged;
    }

    private async Task CopyTextAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(Core.Values.InWords.Shown(text));
        }
    }
}
