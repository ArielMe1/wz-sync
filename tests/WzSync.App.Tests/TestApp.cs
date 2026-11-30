using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(WzSync.App.Tests.TestApp))]

namespace WzSync.App.Tests;

/// <summary>The real app and theme on Avalonia's headless platform, drawn with Skia so screenshots match the screen.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont();
}
