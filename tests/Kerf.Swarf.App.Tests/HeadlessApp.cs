using Avalonia;
using Avalonia.Headless;
using Kerf.Swarf.App;

[assembly: AvaloniaTestApplication(typeof(Kerf.Swarf.App.Tests.HeadlessApp))]

namespace Kerf.Swarf.App.Tests;

/// <summary>Swarf's application on Avalonia's headless platform: no window opens on the machine running the tests (C4).</summary>
public static class HeadlessApp
{
    // Every test of the app a test of what it shows: words with a length left in them that isn't said in the document's unit
    // fail as they are shown, whatever shows them (LengthsCarried).
    static HeadlessApp()
    {
        Avalonia.Controls.TextBlock.TextProperty.Changed.AddClassHandler<Avalonia.Controls.TextBlock>((_, e) => Kerf.Swarf.Tests.LengthsCarried.MustBeSaid(e.NewValue as string));
        Avalonia.Controls.TextBox.TextProperty.Changed.AddClassHandler<Avalonia.Controls.TextBox>((_, e) => Kerf.Swarf.Tests.LengthsCarried.MustBeSaid(e.NewValue as string));
        Avalonia.Controls.ToolTip.TipProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((_, e) => Kerf.Swarf.Tests.LengthsCarried.MustBeSaid(e.NewValue as string));
        Avalonia.Automation.AutomationProperties.NameProperty.Changed.AddClassHandler<Avalonia.StyledElement>((_, e) => Kerf.Swarf.Tests.LengthsCarried.MustBeSaid(e.NewValue as string));
        Avalonia.Automation.AutomationProperties.HelpTextProperty.Changed.AddClassHandler<Avalonia.StyledElement>((_, e) => Kerf.Swarf.Tests.LengthsCarried.MustBeSaid(e.NewValue as string));
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        // The desktop's app, chat panel and all, as its head enables it.
        ChatPanels.Enable();
        return AppBuilder.Configure<SwarfApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia();
    }
}
