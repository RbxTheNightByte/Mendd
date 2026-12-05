using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using MendCore;

namespace MendSetup;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => AppBuilder.Configure<SetupApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
public sealed class SetupApplication : MendApplication
{
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new SetupWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
