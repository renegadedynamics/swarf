using Kerf.Swarf.App.Views;
using Kerf.Swarf.Chat;

namespace Kerf.Swarf.App;

/// <summary>
/// Gives the app its chat panel (C21): called by a head that has one, the desktop's, before its window opens. Kept out of
/// MainView so that a head that doesn't call it never reaches the Anthropic SDK, which trimming can't yet analyse.
/// </summary>
public static class ChatPanels
{
    public static void Enable() => MainView.Chats = view =>
    {
        var memory = new MemoryKeyStore();
        return new ChatPanel(view.Store, () => view.KeyStore ?? memory,
            key => view.ChatClient is { } make ? make(key) : new Anthropic.AnthropicClient { ApiKey = key },
            () => view.EnvironmentKey is { } environment ? environment() : ApiKeys.FromEnvironment(), () => view.Preferences)
        {
            IsVisible = false,
        };
    };
}
