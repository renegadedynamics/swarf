using System.Text.RegularExpressions;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Nothing hands a store (or anything else that posts work) a post that looks <c>Dispatcher.UIThread</c> up when it
/// runs, as <c>a => Dispatcher.UIThread.Post(a)</c> does (C4). Such a post runs on the thread pool, when a result
/// arrives, and the headless tests make a new application and dispatcher for each test: a pool thread that looks the UI
/// thread's dispatcher up between two tests makes the next test's its own, and that test fails at once, before it begins
/// ("The calling thread cannot access this object"). The fix of 24 November 2026 (OnUi.Post()) came back within the
/// day in three test files written beside it, and a guide-picture test failed so in a full run, after 25 ms
/// (25 November 2026). Read from the source, as the fault is in which dispatcher is reached, not in any one result.
/// </summary>
public sealed partial class UiThreadPostTests
{
    // A lambda of one parameter that hands it straight to the dispatcher looked up there and then: an Action<Action> post.
    [GeneratedRegex(@"\b(\w+)\s*=>\s*(?:Avalonia\.Threading\.)?Dispatcher\.UIThread\.(?:Post|Invoke|InvokeAsync)\(\s*\1\s*[,)]")]
    private static partial Regex LookedUpWhenPosted();

    // The desktop head looks the dispatcher up only once it is bound at start-up, for the life of the process (C4); and
    // this file names the fault it looks for.
    private static readonly string[] Allowed = [Path.Combine("src", "Kerf.Swarf.Desktop"), Path.Combine("tests", "Kerf.Swarf.App.Tests", "UiThreadPostTests.cs")];

    [Fact]
    public void No_post_looks_the_UI_threads_dispatcher_up_when_it_runs()
    {
        var root = GuidePage.Root;
        var found = new List<string>();
        foreach (var folder in new[] { "src", "tests" })
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, path);
                var parts = relative.Split(Path.DirectorySeparatorChar);
                if (parts.Contains("bin") || parts.Contains("obj") || Allowed.Any(a => relative == a || relative.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
                {
                    continue;
                }

                // Split on either line ending: a file checked out on Windows has \r\n.
                var lines = File.ReadAllText(path).Split('\n');
                for (var i = 0; i < lines.Length; i++)
                {
                    if (LookedUpWhenPosted().IsMatch(lines[i]))
                    {
                        found.Add($"{relative.Replace(Path.DirectorySeparatorChar, '/')}:{i + 1}: {lines[i].Trim()}");
                    }
                }
            }
        }

        Assert.True(found.Count == 0,
            "These look Dispatcher.UIThread up as each posted action arrives, on the thread pool, where it may be the next test's " +
            "(C4). Post to the dispatcher taken on the UI thread instead: OnUi.Post() for a test's store, or the control's own " +
            "Dispatcher.\n" + string.Join('\n', found));
    }

    [Fact]
    public void The_check_finds_a_post_that_looks_the_dispatcher_up()
    {
        Assert.Matches(LookedUpWhenPosted(), "new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), files);");
        Assert.Matches(LookedUpWhenPosted(), "new StoreWorkspace(store, action => Avalonia.Threading.Dispatcher.UIThread.Invoke(action, DispatcherPriority.Send))");
        Assert.DoesNotMatch(LookedUpWhenPosted(), "var ui = Dispatcher.UIThread; return a => ui.Post(a);");
        Assert.DoesNotMatch(LookedUpWhenPosted(), "box.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => box.Focus());");
    }
}
