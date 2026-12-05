using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MendCore;

namespace MendSetup;

public sealed class SetupWindow : GlassWindow
{
    private string _stage;
    private string? _parent;
    private string? _error;
    private bool _launchFailed;
    private bool _installComplete;
    private bool _preparationFailed;
    private int _percent = 37;
    private string _step = "gettingAssets";
    private string _currentFile = "MendAntivirus.exe";
    private double _megabytesLeft = 84.6;
    private readonly bool _preview;
    private readonly CancellationTokenSource _cancel = new();
    private ProgressBar? _progressBar;
    private TextBlock? _progressText;
    private TextBlock? _stepLabel;
    private TextBlock? _fileLabel;
    private TextBlock? _mbLabel;
    private TextBlock? _componentLabel;
    public string Stage => _stage;
    public bool HasFolderChoice => _parent != null;
    public SetupWindow(string stage = "bootstrap", bool preview = false) : base(stage is "bootstrap" or "installing" ? 640 : 960, stage is "bootstrap" or "installing" ? 420 : 660)
    {
        Title = L.Get("brand") + " · " + L.Get("setup");
        _stage = stage; _preview = preview;
        if (preview && stage == "folder") _parent = @"C:\Program Files";
        LanguageChanged = () => Render(false);
        Closed += (_, _) => _cancel.Cancel();
        Render(false);
        if (!preview) Opened += async (_, _) => await BootstrapAsync();
    }
    public void ChoosePreviewFolder(string? parent) { if (_preview) { _parent = parent; Render(false); } }
    public void ShowStage(string stage) { _stage = stage; Render(false); }
    private void Render(bool animate = true)
    {
        Ui.TypewriterLabels = true;
        try
        {
            RefreshGlass();
            var middle = Ui.Row(9, Ui.Icon("shield", 21), Ui.Label("brand", 14, bold: true));
            middle.HorizontalAlignment = HorizontalAlignment.Center; middle.VerticalAlignment = VerticalAlignment.Center;
            RefreshChrome(middle);
            Control page = _stage switch
            {
                "welcome" => Welcome(),
                "folder" => Folder(),
                "licence" => Licence(),
                "installing" => Installing(),
                _ => Bootstrap()
            };
            SetPage(page, animate);
        }
        finally { Ui.TypewriterLabels = false; }
    }
    private Control Bootstrap()
    {
        var stack = Ui.Stack(14,
            Ui.Row(12, Ui.Icon("spark", 24), Ui.Label("bootstrapTitle", 28, bold: true, type: true)),
            Ui.Label("bootstrapSubtitle", 14, Palette.Muted, type: true));
        stack.Margin = new Thickness(48, 22, 48, 0);
        _progressText = Ui.Text($"{_percent}%", 32, Palette.Accent, true, type: false);
        _stepLabel = Ui.Label(_step, 14, Palette.Muted, type: false);
        var progressHeader = Ui.Columns("*,auto", _stepLabel, _progressText);
        progressHeader.Margin = new Thickness(0, 16, 0, 0);
        _progressBar = Progress();
        stack.Children.Add(progressHeader); stack.Children.Add(_progressBar);
        var offline = Ui.Row(7, Ui.Icon("check", 14, Palette.Good), Ui.Label("offlineBundle", 12, Palette.Muted));
        offline.Margin = new Thickness(0, 10, 0, 0); stack.Children.Add(offline);
        var components = Ui.Row(10);
        foreach (var key in new[] { "runtimeComponent", "uiComponent", "graphicsComponent" })
            components.Children.Add(Ui.Panel(Ui.Row(6, Ui.Icon("check", 12, Palette.Accent), Ui.Label(key, 12, Palette.Muted)), 10, radius: 8));
        stack.Children.Add(components);
        _componentLabel = Ui.Text("", 12, Palette.Muted, type: false);
        _componentLabel.TextWrapping = TextWrapping.NoWrap;
        _componentLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(_componentLabel);
        return stack;
    }
    private ProgressBar Progress() => new()
    {
        Minimum = 0, Maximum = 100, Value = _percent, Height = 7,
        Foreground = Palette.Brush(Palette.Accent), Background = Palette.Brush(Palette.Raised),
        CornerRadius = new CornerRadius(4)
    };
    private Control Welcome()
    {
        var copy = Ui.Stack(20,
            Ui.Label("welcomeTag", 12, Palette.Accent, true, true),
            Ui.Label("welcomeTitle", 44, bold: true, type: true),
            Ui.Label("welcomeText", 16, Palette.Muted, type: true));
        copy.MaxWidth = 480; copy.HorizontalAlignment = HorizontalAlignment.Left;
        var art = new ShieldOrbit { Width = 300, Height = 270, VerticalAlignment = VerticalAlignment.Center };
        var body = Ui.Columns("*,300", copy, art); body.Margin = new Thickness(0, 14, 0, 20);
        var features = Ui.Stack(12);
        foreach (var key in new[] { "welcomeFeature1", "welcomeFeature2", "welcomeFeature3" })
            features.Children.Add(Ui.Row(9, Ui.Icon("check", 16, Palette.Accent), Ui.Label(key, 14, Palette.Muted, type: true)));
        var next = Ui.Button("continue", () => { _stage = "folder"; Render(); }, true, "arrow");
        next.Name = "SetupContinue";
        next.MinWidth = 190;
        return SetupPage(Ui.Stack(0, body, features), Footer(next, Ui.Label("windows", 12, Palette.Muted, type: true)), 1);
    }
    private Control Folder()
    {
        var left = Ui.Stack(20, Ui.Icon("folder", 32), Ui.Label("folderTitle", 36, bold: true, type: true),
            Ui.Label("folderText", 14, Palette.Muted, type: true));
        left.Margin = new Thickness(0, 12, 36, 0);
        var choose = Ui.Button("chooseFolder", async () => await PickFolder(), false, "folder");
        choose.Name = "ChooseFolder";
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        var chosen = Ui.Stack(16, Ui.Label("installHere", 12, Palette.Muted, type: true));
        chosen.Children.Add(Ui.Text(_parent == null ? L.Get("folderNotChosen") : DestinationLabel(), 16, bold: true, type: true));
        chosen.Children.Add(choose);
        if (_parent != null)
        {
            var (available, required) = SpaceInfo();
            var space = Ui.Columns("*,*",
                Ui.Stack(6, Ui.Label("available", 12, Palette.Muted, type: true), Ui.Text(L.Get("spaceFormat", available / 1073741824d), 22, bold: true, type: true)),
                Ui.Stack(6, Ui.Label("required", 12, Palette.Muted, type: true), Ui.Text(L.Get("mbFormat", required / 1048576d), 22, bold: true, type: true)));
            space.Margin = new Thickness(0, 8, 0, 0); chosen.Children.Add(space);
            if (available < required) chosen.Children.Add(Ui.Label("notEnoughSpace", 14, Palette.Bad));
        }
        if (_error != null) chosen.Children.Add(Ui.Text(_error, 12, Palette.Bad));
        var panel = Ui.Panel(chosen, 28); panel.VerticalAlignment = VerticalAlignment.Top; panel.Margin = new Thickness(0, 16, 0, 0);
        var next = Ui.Button("continue", () => { _stage = "licence"; Render(); }, true, "arrow");
        next.Name = "SetupContinue";
        next.IsVisible = _parent != null && SpaceInfo().Available >= SpaceInfo().Required;
        var foot = Footer(next, _parent == null ? Ui.Label("chooseToContinue", 12, Palette.Muted, type: true) : BackButton("welcome"));
        return SetupPage(Ui.Columns("330,*", left, panel), foot, 2);
    }
    private string DestinationLabel()
    {
        if (_preview) return @"C:\Program Files\Mend Antivirus";
        return _parent == null ? "" : Deployment.Destination(_parent);
    }
    private (long Available, long Required) SpaceInfo()
    {
        if (_preview) return (148L * 1073741824, 180L * 1048576);
        try { return Deployment.Space(_parent!); } catch { return (0, Deployment.RequiredBytes); }
    }
    private async Task PickFolder()
    {
        if (_preview) { _parent = @"C:\Program Files"; Render(); return; }
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            { Title = L.Get("folderPicker"), AllowMultiple = false });
            var path = folders.FirstOrDefault()?.TryGetLocalPath();
            if (path == null) return;
            _ = Deployment.Destination(path);
            _parent = path; _error = null;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); _error = L.Get("folderError", ""); }
        Render();
    }
    private Control Licence()
    {
        var heading = Ui.Label("licenceTitle", 32, bold: true, type: true);
        var subtitle = Ui.Label("licenceSubtitle", 14, Palette.Muted, type: true);
        var warning = Ui.Panel(Ui.Stack(10, Ui.Row(10, Ui.Icon("alert", 19, Palette.Bad), Ui.Label("licenceWarning", 14, Palette.Bad, true)),
            Ui.Label("licenceWarningBody", 14)), 20, Palette.Raised, 12);
        var terms = Ui.Stack(18, warning, Ui.Label("licenceHeading", 16, bold: true), Ui.Label("licenceBody", 14, Palette.Muted));
        var scroll = new ScrollViewer { Content = terms, MaxHeight = 262, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var content = Ui.Stack(12, heading, subtitle, scroll);
        var next = Ui.Button("iRead", async () =>
        {
            if (_parent == null && !_preview) { _stage = "folder"; Render(); return; }
            await BeginInstall();
        }, true, "check");
        next.Name = "AcceptLicence";
        return SetupPage(content, Footer(next, BackButton("folder")), 3);
    }
    private Control Installing()
    {
        var title = Ui.Label(_error != null ? (_preparationFailed ? "preparationError" : _launchFailed ? "launchError" : "installError") : _installComplete ? "launching" : "installingTitle", 28, bold: true, type: true);
        var stack = Ui.Stack(14, title, Ui.Label(_preparationFailed ? "bootstrapSubtitle" : "installingText", 14, Palette.Muted, type: true));
        stack.Margin = new Thickness(48, 14, 48, 0);
        _progressText = Ui.Text($"{_percent}%", 32, Palette.Accent, true, type: false);
        _stepLabel = Ui.Label(_preparationFailed ? "checkingPayload" : _installComplete ? "finishing" : "creatingFile", 14, Palette.Muted, type: true);
        stack.Children.Add(Ui.Columns("*,auto", _stepLabel, _progressText));
        _progressBar = Progress(); stack.Children.Add(_progressBar);
        _fileLabel = Ui.Text(_currentFile, 12, Palette.Muted, type: false);
        _fileLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        _mbLabel = Ui.Text(L.Get("mbLeft", _megabytesLeft), 12, Palette.Muted, type: false);
        _mbLabel.IsVisible = !_preparationFailed;
        stack.Children.Add(Ui.Columns("*,auto", _fileLabel, _mbLabel));
        if (_error != null)
        {
            stack.Children.Add(Ui.Text(_error, 12, Palette.Bad));
            stack.Children.Add(Ui.Button("retry", async () =>
            {
                if (_preparationFailed) { _stage = "bootstrap"; _error = null; Render(); await BootstrapAsync(); }
                else if (_launchFailed) Launch(); else await Install();
            }, true));
            if (!_launchFailed && !_preparationFailed)
                stack.Children.Add(Ui.Button("chooseFolder", async () =>
                {
                    await ResizeSmooth(960, 660);
                    DesignWidth = Frame.Width = 960; DesignHeight = Frame.Height = 660;
                    _stage = "folder"; _error = null; Render();
                }));
        }
        return new ScrollViewer { Content = stack };
    }
    private Control BackButton(string stage) => Ui.Button("back", () => { _stage = stage; Render(); });
    private Control Footer(Control action, Control secondary)
    {
        var row = Ui.Columns("*,auto", secondary, action);
        secondary.VerticalAlignment = VerticalAlignment.Center;
        row.Margin = new Thickness(0, 16, 0, 0); return row;
    }
    private Control SetupPage(Control content, Control footer, int step)
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("auto,*,auto"), Margin = new Thickness(52, 8, 52, 32) };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), Margin = new Thickness(0, 0, 0, 24) };
        var keys = new[] { "setupStepWelcome", "setupStepFolder", "setupStepLicence" };
        for (var i = 0; i < 3; i++)
        {
            var line = new Border { Height = 2, Background = Palette.Brush(i < step ? Palette.Accent : Palette.Raised), Margin = new Thickness(0, 0, 10, 0) };
            var item = Ui.Stack(9, Ui.Row(9, Ui.Text($"0{i + 1}", 12, i + 1 == step ? Palette.Accent : Palette.Muted, true), Ui.Label(keys[i], 12, i + 1 == step ? Palette.Text : Palette.Muted)), line);
            Grid.SetColumn(item, i); top.Children.Add(item);
        }
        layout.Children.Add(top);
        Grid.SetRow(content, 1); layout.Children.Add(content);
        Grid.SetRow(footer, 2); layout.Children.Add(footer);
        return layout;
    }
    private async Task BootstrapAsync()
    {
        try
        {
            _preparationFailed = false;
            _percent = 0; UpdateBootstrap("gettingAssets", 0);
            // The runtime/UI libraries are private bundled components, not global
            // prerequisites. Inflate and inspect their genuine bundle entries in
            // memory before asking for a destination. Nothing is downloaded/written.
            var preparation = new Progress<PreparationProgress>(p => UpdateBootstrap(p.Stage, p.Percent, p.Component));
            await BundledPreparation.PrepareAsync(preparation, _cancel.Token);
            UpdateBootstrap("ready", 100); Sound.Play("Success");
            // Render the completed phase before the physical window transition.
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            await ResizeSmooth(960, 660);
            DesignWidth = Frame.Width = 960; DesignHeight = Frame.Height = 660;
            _stage = "welcome"; Render();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Console.Error.WriteLine(ex); _preparationFailed = true; _error = L.Get("preparationErrorDetail"); _stage = "installing"; Render(); }
    }
    private void UpdateBootstrap(string step, int percent, string? component = null)
    {
        _step = step; _percent = percent;
        if (_progressBar != null) _progressBar.Value = percent;
        if (_progressText != null) _progressText.Text = $"{percent}%";
        if (_stepLabel != null) _stepLabel.Text = L.Get(step);
        if (_componentLabel != null && component != null) _componentLabel.Text = component;
    }
    private async Task BeginInstall()
    {
        _stage = "installing"; _percent = 0;
        await ResizeSmooth(640, 440);
        DesignWidth = Frame.Width = 640; DesignHeight = Frame.Height = 440;
        Render();
        if (!_preview) await Install();
    }
    private async Task Install()
    {
        try
        {
            _error = null; _launchFailed = false;
            Render();
            var progress = new Progress<InstallProgress>(p =>
            {
                _percent = p.Percent; _currentFile = p.FileName; _megabytesLeft = p.MegabytesLeft;
                if (_progressBar != null) _progressBar.Value = p.Percent;
                if (_progressText != null) _progressText.Text = $"{p.Percent}%";
                if (_fileLabel != null) _fileLabel.Text = p.FileName;
                if (_mbLabel != null) _mbLabel.Text = L.Get("mbLeft", p.MegabytesLeft);
            });
            await Deployment.InstallAsync(_parent!, progress, _cancel.Token);
            _installComplete = true; Sound.Play("Success"); Render();
            Launch();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Console.Error.WriteLine(ex); _error = L.Get("installErrorDetail"); Render(); }
    }
    private void Launch()
    {
        try
        {
            var state = StateStore.Load(); state.Language = L.Language; StateStore.Save(state);
            Deployment.LaunchAndSelfDelete(_parent!); Close();
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); _launchFailed = true; _error = L.Get("launchErrorText", ""); Render(); }
    }
}
