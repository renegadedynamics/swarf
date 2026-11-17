using System.Runtime.InteropServices.JavaScript;
using Avalonia.Threading;
using Kerf.Swarf.App;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Browser;

/// <summary>
/// What the web app does that the desktop doesn't need (web-app.md, step 2): it keeps the open graph in the page's
/// storage as it changes, so a closed tab doesn't lose it, and offers it back on the next visit; it tells the page when
/// there are unsaved changes, so closing the tab asks first; and the single-threaded build says it will freeze while Kerf
/// works.
/// </summary>
internal static partial class BrowserSession
{
    // The graph as its file would be, and its file's name if it has one.
    private const string Key = "swarf.autosave", NameKey = "swarf.autosave.name";

    [JSImport("globalThis.localStorage.getItem")]
    private static partial string? GetItem(string key);

    [JSImport("globalThis.localStorage.setItem")]
    private static partial void SetItem(string key, string value);

    [JSImport("globalThis.localStorage.removeItem")]
    private static partial void RemoveItem(string key);

    [JSImport("globalThis.swarfSetUnsaved")]
    private static partial void SetUnsaved(bool unsaved);

    [JSImport("globalThis.swarfCanPickToSave")]
    private static partial bool CanPickToSave();

    [JSImport("globalThis.swarfDownload")]
    private static partial void Download([JSMarshalAs<JSType.MemoryView>] Span<byte> data, string name);

    /// <summary>Before the app starts: where the browser has no save picker (Firefox, Safari), saving and exporting
    /// download the file (StorageFiles.Download).</summary>
    public static void UseDownloadsWhereNeeded()
    {
        if (OperatingSystem.IsBrowser() && !CanPickToSave())
        {
            StorageFiles.Download = (data, name) =>
            {
                Download(data, name);
                return Task.CompletedTask;
            };
        }
    }

    public static void Start(MainView view)
    {
        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        var offered = OfferKept(view);

#if SWARF_SINGLE_THREADED
        // Wrong must be loud: without threads Kerf works on the page's only thread, and the page stops responding while
        // it does. Said so a long wait isn't taken for a crash, after any offer of a kept graph (the banner shows one
        // thing at a time).
        _ = Say(offered, () => view.ShowMessage(
            "This is Swarf's basic version, for browsers that can't run the full one (it needs a page that can be " +
            "cross-origin isolated). It works, but it stops responding while Kerf works out a change. For the full " +
            "version, try a recent Chrome, Edge, Firefox or Safari, outside any app that embeds it.",
            error: false, warning: true));
#endif

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var warned = false;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            warned = Keep(view.Store.State, view, warned);
        };

        view.Store.Changed += (before, after) =>
        {
            if (ReferenceEquals(before.Graph, after.Graph) && ReferenceEquals(before.Saved, after.Saved))
            {
                return;
            }

            Try(() => SetUnsaved(after.Dirty));
            // Not until the offer is answered: the empty graph at the start mustn't replace what was kept.
            if (offered.IsCompleted)
            {
                timer.Stop();
                timer.Start(); // a second after the last change: typing doesn't write on every key
            }
        };
    }

    private static async Task Say(Task after, Action say)
    {
        await after;
        say();
    }

    /// <summary>Offers back the graph kept from the last visit, if there is one.</summary>
    private static async Task OfferKept(MainView view)
    {
        string? text = null, keptName = null;
        try
        {
            (text, keptName) = (GetItem(Key), GetItem(NameKey));
        }
        catch (JSException)
        {
            // Storage refused: nothing kept to offer.
        }

        if (text is null)
        {
            return;
        }

        Graph graph;
        try
        {
            graph = GraphFile.Read(text);
        }
        catch (GraphFileException e)
        {
            view.ShowMessage($"The graph kept from your last visit can't be read, so it isn't offered back: {e.Message}");
            return;
        }

        var name = keptName ?? "an untitled graph";
        if (await view.AskAsync($"Swarf kept {name} from your last visit, with changes that weren't saved. Open it?", "Open it"))
        {
            // Unsaved, as it was: Save asks where.
            view.Store.Dispatch(_ => Commands.Opened(graph, keptName ?? "Untitled") with { Saved = Graph.Empty });
        }
        else
        {
            Try(Forget);
        }
    }

    private static void Forget()
    {
        RemoveItem(Key);
        RemoveItem(NameKey);
    }

    /// <summary>Keeps the graph while it has unsaved changes, and forgets it once saved; says once if it can't.</summary>
    private static bool Keep(AppState state, MainView view, bool warned)
    {
        try
        {
            if (state.Dirty && state.Graph.Nodes.Count > 0)
            {
                SetItem(Key, GraphFile.Write(state.Graph));
                if (state.FileName is { } fileName)
                {
                    SetItem(NameKey, fileName);
                }
                else
                {
                    RemoveItem(NameKey);
                }
            }
            else
            {
                Forget();
            }

            return warned;
        }
        catch (JSException e)
        {
            // Full, or storage refused (a private window): the work isn't kept, and the maker should know.
            if (!warned)
            {
                view.ShowMessage($"Swarf can't keep a copy of this graph in the browser ({e.Message}), so save it to a file " +
                                 "before closing the tab.", error: false, warning: true);
            }

            return true;
        }
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (JSException)
        {
            // The page's helpers aren't there (a test page): nothing to tell it.
        }
    }
}
