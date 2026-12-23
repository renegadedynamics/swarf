using System.Runtime.InteropServices.JavaScript;
using Kerf.Swarf.App;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.Browser;

/// <summary>
/// What the web app does that the desktop doesn't need (web-app.md, step 2): it tells the page when there are unsaved
/// changes, so closing the tab asks first; it saves by downloading where the browser can't pick where to save; and the
/// single-threaded build says it will freeze while Kerf works. Keeping a copy of unsaved changes, and offering it back on
/// the next visit, is the app's own (Autosave, in the app), over the page's storage and Web Locks (WebRecoveryStore, <see cref="LocalStorage"/>, <see cref="WebLocks"/>).
/// </summary>
internal static partial class BrowserSession
{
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

#if SWARF_SINGLE_THREADED
        // Wrong must be loud: without threads Kerf works on the page's only thread, and the page stops responding while
        // it does. Said so a long wait isn't taken for a crash.
        view.ShowMessage(
            "This is Swarf's basic version, for browsers that can't run the full one (it needs a page that can be " +
            "cross-origin isolated). It works, but it stops responding while Kerf works out a change. For the full " +
            "version, try a recent Chrome, Edge, Firefox or Safari, outside any app that embeds it.",
            error: false, warning: true);
#endif

        // Report a problem's zip is downloaded, and the mail link opened by the page (C23).
        view.ReportOutlet = new BrowserReportOutlet();
        Ui.Observe(UseRecoveryAsync(view));
        view.Store.Changed += (before, after) =>
        {
            if (!ReferenceEquals(before.Graph, after.Graph) || !ReferenceEquals(before.Saved, after.Saved))
            {
                Try(() => SetUnsaved(after.Dirty));
            }
        };
    }

    /// <summary>Recovery copies in the page's storage, once this tab holds its lock.</summary>
    private static async Task UseRecoveryAsync(MainView view)
    {
        try
        {
            view.UseRecovery(await WebRecoveryStore.CreateAsync(new LocalStorage(), WebLocks.IfAny()));
        }
        catch (Exception e)
        {
            view.ShowMessage($"Swarf can't keep recovery copies in this browser ({e.Message}), so save your work to a file before " +
                             "closing the tab.", error: false, warning: true);
        }
    }

    [JSImport("globalThis.swarfOpenMail")]
    private static partial bool OpenMail(string link);

    /// <summary>The web app's way out for a report: the zip downloaded, as the browser downloads any file (a page has no
    /// folder to show), and the mail link followed by the page, which hands it to the maker's mail program.</summary>
    private sealed class BrowserReportOutlet : IReportOutlet
    {
        public bool Downloads => true;

        public string? Keeps => null;

        public Task<string> PutAsync(string name, byte[] zip)
        {
            try
            {
                Download(zip, name);
            }
            catch (JSException)
            {
                // Said as a zip that couldn't be written, with the address to write to instead.
                throw new IOException("The browser didn't download the zip.");
            }

            return Task.FromResult(name);
        }

        public Task<bool> OpenMailAsync(Uri mail)
        {
            try
            {
                return Task.FromResult(OpenMail(mail.OriginalString));
            }
            catch (JSException)
            {
                return Task.FromResult(false);
            }
        }

        public Task<bool> ShowAsync(string path) => Task.FromResult(false); // downloads: never asked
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
