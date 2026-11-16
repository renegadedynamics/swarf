using Avalonia;
using Avalonia.Headless;
using Kerf.Swarf.App;

[assembly: AvaloniaTestApplication(typeof(Kerf.Swarf.App.Tests.HeadlessApp))]

namespace Kerf.Swarf.App.Tests;

/// <summary>Swarf's application on Avalonia's headless platform: no window opens on the machine running the tests (C4).</summary>
public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp()
    {
        // The desktop's app, chat panel and all, as its head enables it.
        ChatPanels.Enable();
        return AppBuilder.Configure<SwarfApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia();
    }
}
