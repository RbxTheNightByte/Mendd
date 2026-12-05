using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using MendCore;

namespace MendAntivirus;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => AppBuilder.Configure<AntivirusApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
public sealed class AntivirusApplication : MendApplication
{
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new AntivirusWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
