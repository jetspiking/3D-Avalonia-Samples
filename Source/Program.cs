using System;
using Avalonia;

namespace nbod3d.App;

public static class Program
{
    [STAThread]
    public static void Main(String[] args)
    {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder
            .Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions
            {
                RenderingMode = new Win32RenderingMode[]
                {
                    Win32RenderingMode.AngleEgl
                }
            });
    }
}
