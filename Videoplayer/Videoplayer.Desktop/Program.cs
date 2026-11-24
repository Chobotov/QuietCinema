using System;
using Avalonia;
using Videoplayer.Desktop.Audio;
using Videoplayer.Desktop.Input;
using Videoplayer.Services;

namespace Videoplayer.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        AudioOutputFactory.Create = static () => new WasapiAudioOutput();
        CursorPositionProviderFactory.Create = static () => new WindowsCursorPositionProvider();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
