using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>
/// The graph open in the app, for an assistant connected over MCP (C21): its edits go through the app's store on the UI
/// thread, so the maker sees them as they happen and can undo each one.
/// </summary>
/// <param name="store">The app's store.</param>
/// <param name="onUi">Runs an action on the UI thread and waits for it, passing on any exception (Avalonia's
/// <c>Dispatcher.UIThread.Invoke</c> in the app).</param>
public sealed class StoreWorkspace(AppStore store, Action<Action> onUi) : IWorkspace
{
    public Registry Registry => store.Registry;

    // The state is immutable, so reading it from the assistant's thread is safe; changing it is the UI thread's.
    public AppState State => store.State;

    public void Apply(Func<AppState, AppState> command)
    {
        // The fault is caught and said on the UI thread, by the store; it is thrown here, on the assistant's own thread,
        // so the reply says it, whatever the UI thread's dispatcher does with an exception thrown inside it.
        SwarfFault? fault = null;
        onUi(() => fault = store.Dispatch(command));
        if (fault is not null)
        {
            throw new SwarfFaultException(fault);
        }
    }

    public async Task Settle(CancellationToken cancellationToken = default)
    {
        // A newer evaluation can start while waiting (the maker edits too): wait until the latest one has finished.
        while (true)
        {
            var idle = store.Idle;
            await idle.WaitAsync(cancellationToken).ConfigureAwait(false);
            if (ReferenceEquals(idle, store.Idle))
            {
                return;
            }
        }
    }
}
