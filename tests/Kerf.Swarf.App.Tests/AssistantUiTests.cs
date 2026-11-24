using System.IO.Pipes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Assist;
using Kerf.Swarf.State;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>An assistant on the graph open in the app (C21): its edits arrive through the app's store on the UI thread,
/// marked; the maker sees that it's connected, and can disconnect it.</summary>
public sealed class AssistantUiTests
{
    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    // The UI thread's work runs while the test waits for something done on another thread.
    private static async Task Until(Func<bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!done())
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("It didn't happen.");
            }
        }
    }

    [AvaloniaFact]
    public async Task An_assistant_edits_the_open_graph_and_the_maker_can_disconnect_it()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        var pipe = $"swarf-test-{Guid.NewGuid():N}";
        var workspace = new StoreWorkspace(view.Store, action => view.Dispatcher.Invoke(action)); // called from the host's thread: the view's own dispatcher (OnUi)
        await using var host = new AssistHost(() => workspace, pipe);
        host.ConnectedChanged += n => view.Dispatcher.Post(() => view.ShowAssistants(n, host.DisconnectAll)); // raised on the host's thread (OnUi)
        host.Start();

        var stream = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await stream.ConnectAsync(5000, TestContext.Current.CancellationToken);
        var connecting = McpClient.CreateAsync(new StreamClientTransport(stream, stream), cancellationToken: TestContext.Current.CancellationToken);
        await Until(() => connecting.IsCompleted);
        await using var client = await connecting;
        await Until(() => Find<Border>(view, "Assistants").IsVisible);
        Assert.Contains("An assistant is connected", Find<TextBlock>(view, "AssistantsText").Text);

        var call = client.CallToolAsync("add", new Dictionary<string, object?> { ["operation"] = "Box", ["name"] = "plate" },
                                        cancellationToken: TestContext.Current.CancellationToken).AsTask();
        await Until(() => call.IsCompleted);
        var said = string.Concat((await call).Content.OfType<TextContentBlock>().Select(t => t.Text));
        Assert.Contains("Added 1 plate", said);
        var node = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.True(node.ByAssistant);
        Assert.Equal("plate", node.Name);
        view.Store.Dispatch(Commands.Undo); // the maker can undo it, as one step
        Assert.Empty(view.Store.State.Graph.Nodes);

        Find<Button>(view, "Disconnect").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => !Find<Border>(view, "Assistants").IsVisible);
    }
}
