using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The banner keeps a message that reports a failure or asks a question until the maker has dealt with it: what is said
/// meanwhile waits its turn, and the banner says how many wait. Before, each message replaced the last, so the report of
/// a failed update was wiped a second later by the offer of that same update.
/// </summary>
public sealed class BannerTests
{
    private static (MainView View, Window Window, MemoryPreferences Preferences) Open()
    {
        var view = new MainView();
        var preferences = new MemoryPreferences();
        preferences.Set("welcome-seen", "yes");
        view.UsePreferences(preferences);
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        return (view, window, preferences);
    }

    private static T? Shown<T>(MainView view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible);

    private static string? Banner(MainView view) => Shown<TextBlock>(view, "BannerText")?.Text;

    private static string? Waiting(MainView view) => Shown<TextBlock>(view, "BannerWaiting")?.Text;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Dismiss(MainView view) => Click(Shown<Button>(view, "BannerDismiss")!);

    [AvaloniaFact]
    public void A_failed_update_is_still_said_when_the_offer_of_an_update_comes()
    {
        var (view, window, _) = Open();
        view.ShowMessage("Swarf couldn't update to 0.2.1, so this is still 0.2.0.", error: false, warning: true, waits: true);
        view.ShowOffer("Swarf 0.3.0 is out: you have 0.2.0.", "Update and restart", () => { }, "Update");

        Assert.Equal("Swarf couldn't update to 0.2.1, so this is still 0.2.0.", Banner(view));
        Assert.Equal("1 more message is waiting: it shows when this one is dismissed or answered.", Waiting(view));

        Dismiss(view);
        Assert.Equal("Swarf 0.3.0 is out: you have 0.2.0.", Banner(view));
        Assert.Null(Waiting(view));
        Click(Shown<Button>(view, "Offer.Update.Later")!);
        Assert.Null(Banner(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_question_is_answered_before_a_notice_said_meanwhile_is_shown()
    {
        var (view, window, _) = Open();
        var answer = view.AskAsync("Add Swarf to your applications menu?", "Add to the menu", "No, thanks");
        view.ShowMessage("Copied box1.", error: false);

        Assert.Equal("Add Swarf to your applications menu?", Banner(view));
        Assert.NotNull(Waiting(view));
        Click(Shown<Button>(view, "BannerNo")!);
        Assert.False(await answer);
        Assert.Equal("Copied box1.", Banner(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Three_at_once_are_each_seen_in_turn()
    {
        var (view, window, _) = Open();
        view.ShowMessage("This is Swarf for Intel Macs, running on Apple silicon through Rosetta.", error: false, warning: true, waits: true);
        var asked = view.AskAsync("Swarf's menu entry starts the copy at /a. Start this one instead?", "Start this one", "Keep that one");
        view.ShowMessage("Swarf's 3D view can't draw.");

        Assert.Equal("This is Swarf for Intel Macs, running on Apple silicon through Rosetta.", Banner(view));
        Assert.Equal("2 more messages are waiting: the next shows when this one is dismissed or answered.", Waiting(view));

        Dismiss(view);
        Assert.Equal("Swarf's menu entry starts the copy at /a. Start this one instead?", Banner(view));
        Click(Shown<Button>(view, "BannerYes")!);
        Assert.True(await asked);
        Assert.Equal("Swarf's 3D view can't draw.", Banner(view));
        Assert.Null(Waiting(view));
        Dismiss(view);
        Assert.Null(Banner(view));
        window.Close();
    }

    [AvaloniaFact]
    public void Passing_notices_replace_each_other_as_before()
    {
        var (view, window, _) = Open();
        view.ShowMessage("Copied box1.", error: false);
        view.ShowMessage("Copied box2.", error: false);
        Assert.Equal("Copied box2.", Banner(view));
        Assert.Null(Waiting(view));

        // And a failure replaces a passing notice: it's the notice that passes.
        view.ShowMessage("bracket.swarf couldn't be saved.");
        Assert.Equal("bracket.swarf couldn't be saved.", Banner(view));
        Assert.Null(Waiting(view));

        // Behind a failure, only the latest passing notice waits, and the same failure said again isn't said twice.
        view.ShowMessage("Copied box3.", error: false);
        view.ShowMessage("Copied box4.", error: false);
        view.ShowMessage("bracket.swarf couldn't be saved.");
        Assert.Equal(["Copied box4."], view.Waiting);
        window.Close();
    }

    [AvaloniaFact]
    public void A_withdrawn_message_goes_whether_shown_or_waiting()
    {
        var (view, window, _) = Open();
        view.ShowMessage("The file couldn't be saved.");
        view.ShowMessage(BlankViewWatch.NotYet, error: false, warning: true, waits: true);
        view.WithdrawMessage(BlankViewWatch.NotYet);
        Assert.Empty(view.Waiting);
        Assert.Null(Waiting(view));

        view.ShowMessage(BlankViewWatch.NotYet, error: false, warning: true, waits: true);
        Dismiss(view);
        Assert.Equal(BlankViewWatch.NotYet, Banner(view));
        view.WithdrawMessage(BlankViewWatch.NotYet);
        Assert.Null(Banner(view));
        window.Close();
    }

    // ----- An update that failed, and the offer of it again

    private const string Log = """
        [update:5230] [11:01:02] [INFO] Starting Velopack Updater (1.2.161)
        [update:5230] [11:01:09] [ERROR] Apply error: pkexec failed with status: ExitStatus(126)
        """;

    [AvaloniaFact]
    public void The_last_tries_failure_is_said_in_the_offer_of_the_same_update_and_forgotten_only_once_dismissed()
    {
        var (view, window, preferences) = Open();
        preferences.Set(UpdateAttempt.Preference, UpdateAttempt.Record("0.2.1", "0.2.0"));
        var applied = 0;
        UpdateAttempt.Present(view, "0.2.0", Log, "/tmp/velopack_Swarf.log", "0.2.1", null, () => applied++);

        Assert.Equal("Swarf 0.2.1 is out: you have 0.2.0. The last try didn't finish: Velopack, which applies updates, said: \"Apply error: pkexec failed with status: ExitStatus(126)\" " +
                     "(its log: /tmp/velopack_Swarf.log). The guide's troubleshooting page says what to try.", Banner(view));
        Assert.Null(Waiting(view));
        // Shown, but not yet dealt with: a Swarf closed now says it again at the next start.
        Assert.Equal(UpdateAttempt.Record("0.2.1", "0.2.0"), preferences.Get(UpdateAttempt.Preference));

        Click(Shown<Button>(view, "Offer.Update.Later")!);
        Assert.Equal("", preferences.Get(UpdateAttempt.Preference));
        Assert.Equal(0, applied);
        window.Close();
    }

    [AvaloniaFact]
    public void A_failure_to_reach_another_version_is_said_before_the_offer_and_both_are_seen()
    {
        var (view, window, preferences) = Open();
        preferences.Set(UpdateAttempt.Preference, UpdateAttempt.Record("0.2.1", "0.2.0"));
        UpdateAttempt.Present(view, "0.2.0", Log, "/tmp/velopack_Swarf.log", "0.2.2", null, () => { });

        Assert.StartsWith("Swarf couldn't update to 0.2.1, so this is still 0.2.0.", Banner(view), StringComparison.Ordinal);
        Assert.Equal(["Swarf 0.2.2 is out: you have 0.2.0."], view.Waiting);
        Dismiss(view);
        Assert.Equal("", preferences.Get(UpdateAttempt.Preference));
        Assert.Equal("Swarf 0.2.2 is out: you have 0.2.0.", Banner(view));

        // Offline: no offer, and the failure still said.
        Click(Shown<Button>(view, "Offer.Update.Later")!);
        preferences.Set(UpdateAttempt.Preference, UpdateAttempt.Record("0.2.1", "0.2.0"));
        UpdateAttempt.Present(view, "0.2.0", null, "/tmp/velopack_Swarf.log", null, null, () => { });
        Assert.StartsWith("Swarf couldn't update to 0.2.1", Banner(view), StringComparison.Ordinal);
        window.Close();
    }
}
