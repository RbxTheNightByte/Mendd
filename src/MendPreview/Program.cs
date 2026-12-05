using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MendAntivirus;
using MendCore;
using MendSetup;

namespace MendPreview;

internal static class Program
{
    private static int _checks;
    [STAThread]
    public static int Main(string[] args)
    {
        var output = Path.GetFullPath(args.FirstOrDefault() ?? "screenshots");
        Directory.CreateDirectory(output);
        Ui.ReducedMotion = true;
        AppBuilder.Configure<MendApplication>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();
        try
        {
            Screens(output);
            InteractionChecks();
            ServiceChecks();
            MotionChecks();
            Console.WriteLine($"PASS: {_checks} assertions; screenshots saved to {output}");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    private static UserState Fixture(bool loggedIn = true, string language = "ru") => new()
    {
        Nickname = "mend_nova", Password = "7A4B9C2D", LoggedIn = loggedIn, Language = language
    };
    private static ScanRecord Record()
    {
        var types = new[] { "Trojan", "Spyware", "Adware", "Riskware", "Suspicious" };
        var files = new[] { "kernel32.dll", "user32.dll", @"drivers\acpi.sys", "ntdll.dll", @"wbem\WmiPrvSE.exe", @"en-US\shell32.dll.mui", "crypt32.dll", "wininet.dll", "dwmapi.dll" };
        return new ScanRecord(new DateTimeOffset(2026, 12, 5, 11, 30, 0, TimeSpan.Zero),
            Enumerable.Range(0, 67).Select(i => new Threat(types[i % types.Length], @"C:\Windows\System32\" + files[i % files.Length], 99 - i)).ToList(),
            new() { "scan.started", "folders.enumerated|124", "files.enumerated|17804", "catalog.system32", "threats.found|67", "scan.completed" });
    }
    private static void Screens(string output)
    {
        L.Language = "ru"; Palette.Apply(Fixture());
        foreach (var stage in new[] { "bootstrap", "welcome", "folder", "licence", "installing" })
        {
            var w = new SetupWindow(stage, true);
            Capture(w, output, "setup-" + stage + "-ru"); w.Close();
        }
        var folderEmpty = new SetupWindow("folder", true);
        folderEmpty.ChoosePreviewFolder(null);
        Capture(folderEmpty, output, "setup-folder-empty-ru"); folderEmpty.Close();
        var resizedSetup = new SetupWindow("welcome", true) { Width = 760, Height = 530 };
        Capture(resizedSetup, output, "setup-resized-ru"); resizedSetup.Close();
        var englishSetup = new SetupWindow("welcome", true);
        L.Language = "en"; englishSetup.ShowStage("licence");
        Capture(englishSetup, output, "setup-licence-en"); englishSetup.Close();
        var guide = new AntivirusWindow(Fixture(false), true);
        Capture(guide, output, "app-guide-ru"); guide.Close();
        var profile = new AntivirusWindow(Fixture(false), true, "profile");
        Capture(profile, output, "app-profile-ru");
        profile.SetProfileFields("wrong_nickname", "wrong_password");
        Capture(profile, output, "app-login-error-ru");
        profile.SetProfileFields("mend_nova", "7A4B9C2D");
        Capture(profile, output, "app-login-ready-ru"); profile.Close();
        var idle = new AntivirusWindow(Fixture(), true);
        Capture(idle, output, "app-scan-idle-ru"); idle.Close();
        var scan = new AntivirusWindow(Fixture(), true, "scan", "scanning");
        Capture(scan, output, "app-scanning-ru"); scan.Close();
        var recordState = Fixture(); recordState.LastScan = Record();
        var results = new AntivirusWindow(recordState, true, "scan", "results");
        Capture(results, output, "app-results-ru");
        Run(results.BeginScanAsync());
        Capture(results, output, "app-repeat-scan-ru");
        Click(results, "JournalToggle");
        Capture(results, output, "app-journal-ru"); results.Close();
        var settings = new AntivirusWindow(Fixture(), true, "settings");
        Capture(settings, output, "app-settings-logic-ru");
        settings.ShowSettings("colours");
        Capture(settings, output, "app-settings-customization-ru");
        Click(settings, "Preset_Arctic");
        Capture(settings, output, "app-preset-arctic-ru");
        Click(settings, "Preset_Sunset");
        Capture(settings, output, "app-preset-sunset-ru");
        Click(settings, "Preset_Arctic");
        settings.Navigate("scan");
        Capture(settings, output, "app-scan-arctic-ru");
        settings.ShowSettings("logic");
        var theme = Find<ToggleSwitch>(settings, "Toggle_theme");
        theme.IsChecked = true; Pump();
        Capture(settings, output, "app-light-theme-ru");
        settings.Navigate("scan");
        Capture(settings, output, "app-light-scan-ru"); settings.Close();
        var english = new AntivirusWindow(Fixture(true, "en"), true, "settings");
        Capture(english, output, "app-settings-en"); english.Close();
        var narrow = new AntivirusWindow(Fixture(), true);
        narrow.Width = 820; narrow.Height = 580;
        Capture(narrow, output, "app-resized-ru"); narrow.Close();
        var generated = Fixture(false);
        generated.Nickname = "mend_8a19d4ef"; generated.Password = "7A4B9C2D18F0E365";
        var fullProfile = new AntivirusWindow(generated, true, "profile");
        Capture(fullProfile, output, "app-generated-profile-ru"); fullProfile.Close();
        generated.LoggedIn = true;
        var longAccount = new AntivirusWindow(generated, true);
        Capture(longAccount, output, "app-generated-account-ru"); longAccount.Close();
        Ui.ReducedMotion = false;
        var depth = new AntivirusWindow(Fixture(), true);
        depth.Show(); Pump();
        var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        clock.Tick += (_, _) => AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        clock.Start();
        depth.MouseMove(new Point(100, 160)); Run(Task.Delay(800));
        Capture(depth, output, "app-parallax-left-ru");
        depth.MouseMove(new Point(1000, 650)); Run(Task.Delay(800));
        Capture(depth, output, "app-parallax-right-ru");
        clock.Stop(); depth.Close(); Ui.ReducedMotion = true;
    }
    private static void Capture(Window window, string output, string name)
    {
        window.Show(); Pump(); window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        Pump();
        // Actual Avalonia controls are rendered through Skia, not HTML or painted stand-ins.
        using var bitmap = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Skia did not produce a frame.");
        bitmap.Save(Path.Combine(output, name + ".png"));
        Check(new FileInfo(Path.Combine(output, name + ".png")).Length > 5000, name + " contains a rendered UI");
        Console.WriteLine("SCREEN " + name);
    }
    private static void InteractionChecks()
    {
        var state = Fixture(false);
        var window = new AntivirusWindow(state, true);
        window.Show(); Pump();
        Check(!Find<Button>(window, "ScanNow").IsHitTestVisible, "scan is gated before login");
        Click(window, "Tab_profile");
        Check(window.CurrentPage == "profile", "Profile tab opens via UI control");
        window.SetProfileFields("wrong", state.Password);
        Check(!window.LoginVisible, "mismatch hides Login");
        window.SetProfileFields(state.Nickname.ToUpperInvariant(), state.Password);
        Check(!window.LoginVisible, "credentials are case-sensitive");
        window.SetProfileFields(state.Nickname, state.Password);
        Check(window.LoginVisible, "exact credentials reveal Login");
        Click(window, "LoginButton");
        Check(state.LoggedIn && window.CurrentPage == "scan", "Login ends guide on Scan");
        Check(!window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "Tab_profile"), "Profile tab removed after login");
        Click(window, "Tab_settings"); Pump();
        Check(!Find<ToggleSwitch>(window, "Toggle_scanSystem").IsEnabled, "System32 locked on");
        Check(!Find<ToggleSwitch>(window, "Toggle_tray").IsEnabled, "tray preference locked on");
        var update = Find<ToggleSwitch>(window, "Toggle_automaticUpdates"); update.IsChecked = false;
        Check(!state.AutomaticUpdates, "updates saves preference");
        Find<ToggleSwitch>(window, "Toggle_gamingMode").IsChecked = true;
        Check(state.GamingMode, "gaming saves preference");
        Click(window, "Settings_colours");
        Check(!window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "Preset_Crimson"), "Crimson preset removed");
        foreach (var name in new[] { "Arctic", "Sunset", "Default" })
        {
            Click(window, "Preset_" + name); Check(state.Preset == name, name + " preset applied");
        }
        Find<ColorPicker>(window, "Colour_accent").Color = Color.Parse("#74C6DC"); Pump();
        Check(state.Accent == "#74C6DC" && Palette.Accent == "#74C6DC", "custom picker updates live token");
        Check(Palette.ActionBrush.GradientStops[0].Color == Color.Parse("#74C6DC"), "custom picker updates primary gradient live");
        Click(window, "Tab_scan");
        Run(window.BeginScanAsync());
        Check(state.LastScan != null && window.ScanView == "results", "first scan completes");
        var before = state.LastScan;
        Run(window.BeginScanAsync());
        Check(ReferenceEquals(before, state.LastScan), "repeat scan reuses original journal");
        var originalOut = Console.Out; using var writer = new StringWriter(); Console.SetOut(writer);
        Click(window, "CleanButton"); Console.SetOut(originalOut);
        Check(writer.ToString().Trim() == "Hello World" && ReferenceEquals(before, state.LastScan), "Clean prints Hello World only and preserves journal");
        window.Close();
        L.Language = "ru";
        var setup = new SetupWindow("welcome", true);
        setup.Show(); Pump(); Click(setup, "SetupContinue");
        setup.ChoosePreviewFolder(null);
        Check(!setup.HasFolderChoice && !Find<Button>(setup, "SetupContinue").IsVisible, "setup Continue hidden before folder choice");
        Click(setup, "ChooseFolder");
        Check(setup.HasFolderChoice && Find<Button>(setup, "SetupContinue").IsVisible, "setup folder choice reveals Continue");
        Click(setup, "SetupContinue"); Check(setup.Stage == "licence", "setup advances to licence");
        Click(setup, "AcceptLicence"); Check(setup.Stage == "installing", "licence acceptance advances to compact install");
        setup.Close();
        var preparation = new SetupWindow("bootstrap", true);
        preparation.Show(); Pump();
        var hasPayload = typeof(Deployment).Assembly.GetManifestResourceNames().Contains("MendSetup.Payload.MendAntivirus.exe.gz");
        var prepareUi = (Task)typeof(SetupWindow).GetMethod("BootstrapAsync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(preparation, null)!;
        Run(prepareUi);
        Check(preparation.Stage == (hasPayload ? "welcome" : "installing"),
            hasPayload ? "real verified bootstrap reaches welcome" : "missing payload fails into retry UI, never welcome");
        Check(!preparation.HasFolderChoice, "bootstrap verification writes no installation destination");
        preparation.Close();
        foreach (var lang in new[] { "ru", "en" })
        {
            L.Language = lang;
            foreach (var key in L.Keys) Check(!string.IsNullOrWhiteSpace(L.Get(key, "1", "2", "3")), "localisation " + lang + "/" + key);
        }
    }
    private static void ServiceChecks()
    {
        var output = new List<ScanProgress>();
        var watch = Stopwatch.StartNew();
        var record = new DemoScanEngine().ScanAsync(new SyncProgress<ScanProgress>(output.Add)).GetAwaiter().GetResult();
        Check(record.Threats.Count is >= 50 and <= 90, "50–90 inclusive threat count");
        Check(record.Threats.All(t => t.Suspicion is >= 0 and <= 100), "0–100 suspicion");
        Check(record.Threats.Select(t => t.Suspicion).SequenceEqual(record.Threats.Select(t => t.Suspicion).OrderDescending()), "threat ordering");
        Check(output.First().Phase == "folders" && output.Last().Percent == 100, "folder-first and completion");
        Check(output.Select(p => p.Percent).SequenceEqual(output.Select(p => p.Percent).Order()), "monotonic progress");
        Check(watch.Elapsed.TotalSeconds < 60, "under 60 seconds");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        try { new DemoScanEngine().ScanAsync(new SyncProgress<ScanProgress>(_ => { }), cancellation.Token).GetAwaiter().GetResult(); throw new Exception("Cancellation not honoured"); }
        catch (OperationCanceledException) { Check(true, "pre-cancellation"); }
        var credentials = new UserState();
        Check(credentials.Nickname != new UserState().Nickname && credentials.Password != new UserState().Password, "random credentials");
        Check(credentials.Background == "#050506" && credentials.Accent == "#FF4D58", "new profiles default to black and red");
        var normalize = typeof(StateStore).GetMethod("Normalize", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var legacy = new UserState { Background = "#110D1D", Accent = "#A585FF" };
        normalize.Invoke(null, new object[] { legacy });
        Check(legacy.Background == "#050506" && legacy.Accent == "#FF4D58", "legacy Default migrates");
        legacy.Preset = "Crimson"; normalize.Invoke(null, new object[] { legacy });
        Check(legacy.Preset == "Default", "removed Crimson migrates");
        var custom = new UserState { Preset = "Custom", Background = "#123456", Accent = "#654321" };
        normalize.Invoke(null, new object[] { custom });
        Check(custom.Background == "#123456" && custom.Accent == "#654321", "migration preserves custom colours");
        Sound.Play("not-an-asset"); Sound.Play("Click");
        Check(true, "unavailable audio is safe");
    }
    private static void MotionChecks()
    {
        Ui.ReducedMotion = false;
        var label = Ui.Text("Проверка анимации · Animation check", 18, type: true);
        var window = new Window { Width = 500, Height = 200, Content = label };
        window.Show(); Pump();
        Check(label.Text == "", "typewriter begins empty");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) => AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        timer.Start();
        Run(Task.Delay(90));
        Check(label.Text is { Length: > 0 and < 34 }, "typewriter advances character by character");
        Run(Task.Delay(500));
        Check(label.Text == "Проверка анимации · Animation check", "typewriter reaches complete Cyrillic copy");
        Run(Ui.Enter(label).WaitAsync(TimeSpan.FromSeconds(5)));
        Check(true, "back-eased page animation runs");
        Run(Ui.Dissolve(label).WaitAsync(TimeSpan.FromSeconds(5)));
        Check(true, "dissolve animation runs");
        window.Close();
        var depth = new AntivirusWindow(Fixture(), true);
        depth.Show(); Pump();
        depth.MouseMove(new Point(1000, 650));
        Run(Task.Delay(300));
        Check(depth.TiltX > .3 && depth.TiltY > .3, "pointer drives three-dimensional parallax tilt");
        depth.MouseMove(new Point(depth.Bounds.Width / 2, depth.Bounds.Height / 2));
        Run(Task.Delay(1500));
        Check(Math.Abs(depth.TiltX) < .03 && Math.Abs(depth.TiltY) < .03, $"tilt springs back to neutral ({depth.TiltX:0.000}, {depth.TiltY:0.000}; {depth.Bounds})");
        depth.Close(); timer.Stop(); Ui.ReducedMotion = true;
    }
    private sealed class SyncProgress<T>(Action<T> callback) : IProgress<T> { public void Report(T value) => callback(value); }
    private static T Find<T>(Window w, string name) where T : Control
        => w.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    private static void Click(Window w, string name)
    {
        Pump();
        var control = Find<Button>(w, name);
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), w)!.Value;
        w.MouseMove(centre); w.MouseDown(centre, MouseButton.Left); w.MouseUp(centre, MouseButton.Left); Pump();
    }
    private static void Run(Task task)
    {
        if (task.IsCompleted) { task.GetAwaiter().GetResult(); Pump(); return; }
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
        Dispatcher.UIThread.PushFrame(frame);
        task.GetAwaiter().GetResult(); Pump();
    }
    private static void Pump() { Dispatcher.UIThread.RunJobs(); }
    private static void Check(bool pass, string label)
    {
        if (!pass) throw new InvalidOperationException("FAIL: " + label);
        _checks++;
    }
}
