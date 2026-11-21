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
/// <param name="makers">The app's preferences, where the maker's own rows are kept, as they are when a tool asks; none if
/// null.</param>
public sealed class StoreWorkspace(AppStore store, Action<Action> onUi, Func<IPreferences?>? makers = null) : IWorkspace
{
    public Registry Registry => store.Registry;

    public IPreferences? Makers => makers?.Invoke();

    // The state is immutable, so reading it from the assistant's thread is safe; changing it is the UI thread's.
    public AppState State => store.State;

    public event Action<string>? Noticed
    {
        add => store.Noticed += value;
        remove => store.Noticed -= value;
    }

    public void Apply(Func<AppState, AppState> command)
    {
        // The fault is caught and said on the UI thread, by the store; it is thrown here, on the assistant's own thread,
        // so the reply says it, whatever the UI thread's dispatcher does with an exception thrown inside it. One raised by
        // the store's work inside the command (results put in the state as the edit is made) is the call's too.
        using var heard = new Heard(store, _ => true);
        SwarfFault? fault = null;
        // Not held behind a question the maker is asked (AppStore.HoldsTheDocument): the question is worked out again when answered.
        onUi(() => fault = store.Unheld(() => store.Dispatch(command)));
        if ((fault ?? heard.First) is { } met)
        {
            throw new SwarfFaultException(met);
        }
    }

    public async Task Settle(CancellationToken cancellationToken = default)
    {
        // A fault in the store's posted work while the call waits (results arriving, a fill, giving up on what is owed)
        // is the call's failure (C21): the store says it to the maker, and finishes Idle; the reply must say it too, not
        // give what was left being worked out or held back as if it were the answer. Only the store's own work is heard:
        // a command the maker runs meanwhile that meets a fault is theirs, said to them, and not this call's.
        using var heard = new Heard(store, fault => fault.During == FaultDuring.Results);
        // A newer evaluation can start while waiting (the maker edits too): wait until the latest one has finished.
        while (true)
        {
            var idle = store.Idle;
            await idle.WaitAsync(cancellationToken).ConfigureAwait(false);
            if (heard.First is { } fault)
            {
                throw new SwarfFaultException(fault);
            }

            if (ReferenceEquals(idle, store.Idle))
            {
                return;
            }
        }
    }

    // The faults the store raises while a call waits on it: raised on the UI thread, read on the assistant's. The store
    // raises a fault before it lets Idle finish, so one that ends the wait is always heard.
    private sealed class Heard : IDisposable
    {
        private readonly AppStore _store;
        private readonly Action<SwarfFault> _listen;
        private SwarfFault? _first;

        public Heard(AppStore store, Func<SwarfFault, bool> ours)
        {
            _store = store;
            _listen = fault =>
            {
                if (ours(fault))
                {
                    Interlocked.CompareExchange(ref _first, fault, null);
                }
            };
            store.Faulted += _listen;
        }

        public SwarfFault? First => Volatile.Read(ref _first);

        public void Dispose() => _store.Faulted -= _listen;
    }
}
