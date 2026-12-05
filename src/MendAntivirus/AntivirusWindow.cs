using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MendCore;

namespace MendAntivirus;

public sealed class AntivirusWindow : GlassWindow
{
    private readonly UserState _state;
    private readonly bool _preview;
    private string _page;
    private string _scanView;
    private string _settingsPage = "logic";
    private bool _alreadyFound;
    private bool _guideDone;
    private bool _showJournal;
    private string? _notice;
    private string _typedNickname = "";
    private string _typedPassword = "";
    private TextBox? _nicknameBox;
    private TextBox? _passwordBox;
    private TextBlock? _matchLabel;
    private Button? _loginButton;
    private ProgressBar? _scanProgressBar;
    private TextBlock? _scanPercent;
    private TextBlock? _scanPhase;
    private TextBlock? _scanPath;
    private StackPanel? _liveJournal;
    private CancellationTokenSource? _scanCancellation;
    private readonly List<string> _scanPaths = new();
    private int _percent = 46;
    private string _phase = "files";
    private string _currentPath = @"C:\Windows\System32\drivers\acpi.sys";
    public UserState State => _state;
    public string CurrentPage => _page;
    public string ScanView => _scanView;
    public bool LoginVisible => _loginButton?.IsVisible == true;
    public AntivirusWindow(UserState? state = null, bool preview = false, string page = "scan", string scanView = "idle") : base(1120, 780)
    {
        _state = state ?? StateStore.Load(); _preview = preview;
        _page = page; _scanView = scanView;
        L.Language = _state.Language;
        Palette.Apply(_state);
        Title = L.Get("brand");
        LanguageChanged = () => { _state.Language = L.Language; Save(); Render(); };
        Closed += (_, _) => _scanCancellation?.Cancel();
        EnableParallax();
        Render(false);
    }
    private void Save() { if (!_preview) StateStore.Save(_state); }
    private void Render(bool animate = true)
    {
        Palette.Apply(_state); RefreshGlass();
        var tabs = Ui.Row(5);
        tabs.VerticalAlignment = VerticalAlignment.Center; tabs.HorizontalAlignment = HorizontalAlignment.Center;
        foreach (var key in _state.LoggedIn ? new[] { "settings", "scan" } : new[] { "settings", "scan", "profile" })
        {
            var item = key;
            var b = Ui.Button(key, () => Navigate(item), false, key == "profile" ? "user" : key);
            b.Name = "Tab_" + key; b.MinHeight = 40; b.Padding = new Thickness(16, 9);
            b.Background = _page == key ? Palette.Brush(Palette.Raised) : Brushes.Transparent;
            tabs.Children.Add(b);
        }
        var account = Ui.Row(8);
        account.HorizontalAlignment = HorizontalAlignment.Right; account.VerticalAlignment = VerticalAlignment.Center;
        var lang = LanguageSwitch(); lang.Margin = new Thickness(0); account.Children.Add(lang);
        if (_state.LoggedIn)
        {
            var initial = _state.Nickname.Length > 0 ? _state.Nickname[..1].ToUpperInvariant() : "M";
            account.Children.Add(new Border
            {
                Background = Palette.Brush(Palette.Raised), CornerRadius = new CornerRadius(18), Width = 34, Height = 34,
                Child = new TextBlock { Text = initial, Foreground = Palette.Brush(Palette.Accent), FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            var name = Ui.Text(_state.Nickname, 12, bold: true); name.MaxWidth = 95; name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = VerticalAlignment.Center;
            account.Children.Add(name);
        }
        account.Margin = new Thickness(0, 0, 24, 0);
        RefreshChrome(tabs, account);
        var main = _page switch
        {
            "profile" => Profile(),
            "settings" => Settings(),
            _ => _scanView switch { "scanning" => Scanning(), "results" => Results(), _ => ScanIdle() }
        };
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,42") };
        layout.Children.Add(main);
        var footer = Ui.Columns("*,auto", Ui.Row(8, Ui.Icon("shield", 14, Palette.Muted), Ui.Label("brand", 12, Palette.Muted)), Ui.Label("version", 12, Palette.Muted));
        footer.Margin = new Thickness(36, 0, 36, 12); footer.Opacity = .62;
        Grid.SetRow(footer, 1); layout.Children.Add(footer);
        SetPage(layout, animate);
    }
    public void Navigate(string page)
    {
        if (page == "profile" && _state.LoggedIn) return;
        _page = page; _notice = null; Render();
    }
    public void ShowSettings(string category) { _page = "settings"; _settingsPage = category; Render(false); }
    public void SetProfileFields(string nickname, string password)
    {
        if (_nicknameBox == null || _passwordBox == null) return;
        _nicknameBox.Text = nickname; _passwordBox.Text = password; ValidateCredentials();
    }
    private Control Profile()
    {
        var intro = Ui.Stack(16,
            Ui.Label("guideStep", 12, Palette.Accent, true),
            Ui.Label("profileTitle", 40, bold: true),
            Ui.Label("profileSubtitle", 16, Palette.Muted));
        intro.Margin = new Thickness(0, 16, 54, 0);
        var credentials = Ui.Stack(14, Ui.Row(10, Ui.Icon("user", 18), Ui.Label("generatedCredentials", 14, bold: true)));
        credentials.Children.Add(Credential("nickname", _state.Nickname));
        credentials.Children.Add(Credential("password", _state.Password));
        intro.Children.Add(Ui.Panel(credentials, 24));
        intro.Children.Add(Ui.Row(8, Ui.Icon("lock", 14, Palette.Muted), Ui.Label("credentialsHelp", 12, Palette.Muted)));
        _nicknameBox = Field("nicknamePlaceholder"); _nicknameBox.Name = "NicknameInput";
        _passwordBox = Field("passwordPlaceholder"); _passwordBox.Name = "PasswordInput"; _passwordBox.PasswordChar = '●';
        _nicknameBox.Text = _typedNickname; _passwordBox.Text = _typedPassword;
        _nicknameBox.TextChanged += (_, _) => { _typedNickname = _nicknameBox.Text ?? ""; ValidateCredentials(); };
        _passwordBox.TextChanged += (_, _) => { _typedPassword = _passwordBox.Text ?? ""; ValidateCredentials(); };
        _matchLabel = Ui.Text("", 12, Palette.Bad); _matchLabel.MinHeight = 38;
        _loginButton = Ui.Button("login", Login, true, "arrow"); _loginButton.Name = "LoginButton"; _loginButton.IsVisible = false; _loginButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        ValidateCredentials();
        var form = Ui.Stack(12,
            Ui.Label("localProfile", 22, bold: true),
            Ui.Label("nickname", 12, Palette.Muted), _nicknameBox,
            Ui.Label("password", 12, Palette.Muted), _passwordBox, _matchLabel, _loginButton);
        var formPanel = Ui.Panel(form, 32);
        formPanel.Margin = new Thickness(0, 66, 0, 0); formPanel.VerticalAlignment = VerticalAlignment.Top;
        var grid = Ui.Columns("*,430", intro, formPanel); grid.Margin = new Thickness(64, 30, 64, 20);
        return grid;
    }
    private static Control Credential(string key, string value)
        => Ui.Stack(4, Ui.Label(key, 12, Palette.Muted), Ui.Text(value, 16, Palette.Accent, true));
    private static TextBox Field(string placeholder) => new()
    {
        Watermark = L.Get(placeholder), Background = Palette.Brush(Palette.Raised),
        Foreground = Palette.Brush(Palette.Text), CaretBrush = Palette.Brush(Palette.Accent)
    };
    private void ValidateCredentials()
    {
        if (_nicknameBox == null || _passwordBox == null || _matchLabel == null || _loginButton == null) return;
        var matching = string.Equals(_nicknameBox.Text, _state.Nickname, StringComparison.Ordinal) &&
                       string.Equals(_passwordBox.Text, _state.Password, StringComparison.Ordinal);
        var entered = !string.IsNullOrEmpty(_nicknameBox.Text) && !string.IsNullOrEmpty(_passwordBox.Text);
        _matchLabel.Text = matching ? L.Get("exactMatch") : entered ? L.Get("loginMismatch") : "";
        _matchLabel.Foreground = Palette.Brush(matching ? Palette.Good : Palette.Bad);
        var wasVisible = _loginButton.IsVisible;
        _loginButton.IsVisible = matching;
        if (matching && !wasVisible) _ = Ui.Enter(_loginButton);
    }
    public void Login()
    {
        if (!LoginVisible) return;
        _state.LoggedIn = true; _guideDone = true; Save();
        _page = "scan"; _scanView = "idle"; Sound.Play("Success"); Render();
    }
    private Control ScanIdle()
    {
        var grid = new Grid();
        var title = Ui.Label("scanComputer", 44, bold: true);
        title.MaxWidth = 460; title.LineHeight = 53; title.HorizontalAlignment = HorizontalAlignment.Left;
        var subtitle = Ui.Label("scanSubtitle", 16, Palette.Muted);
        subtitle.MaxWidth = 390; subtitle.HorizontalAlignment = HorizontalAlignment.Left;
        var trigger = Ui.Button("scanNow", async () => await BeginScanAsync());
        trigger.Name = "ScanOrb"; trigger.Content = new ShieldOrbit { Width = 370, Height = 370 };
        trigger.Classes.Add("scan-orb");
        trigger.Background = Brushes.Transparent; trigger.CornerRadius = new CornerRadius(185); trigger.Padding = new Thickness(0); trigger.Width = trigger.Height = 370;
        trigger.HorizontalAlignment = HorizontalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(trigger, L.Get("scanNow"));
        var scan = Ui.Button("scanNow", async () => await BeginScanAsync(), true, "arrow");
        scan.Name = "ScanNow"; scan.HorizontalAlignment = HorizontalAlignment.Left; scan.MinWidth = 230;
        scan.IsHitTestVisible = _state.LoggedIn; scan.Opacity = _state.LoggedIn ? 1 : .48;
        var content = Ui.Stack(18, Ui.Row(8, Ui.Icon("shield", 16), Ui.Label("brand", 14, Palette.Accent, true)), title, subtitle, scan);
        content.Margin = new Thickness(0, 40, 0, 0);
        var details = Ui.Stack(18,
            Ui.Row(12, Ui.Icon("folder", 22, Palette.Muted), Ui.Stack(2, Ui.Label("scanScope", 12, bold: true), Ui.Label("scanScopeDetail", 12, Palette.Muted))),
            Ui.Row(12, Ui.Icon("clock", 22, Palette.Muted), Ui.Stack(2, Ui.Label("scanTime", 12, bold: true), Ui.Label("scanTimeDetail", 12, Palette.Muted))));
        details.Margin = new Thickness(0, 16, 0, 0); content.Children.Add(details);
        var scene = new Grid { Height = 430, Margin = new Thickness(0, 20, 0, 0) };
        var vectors = new VectorField();
        scene.Children.Add(vectors);
        scene.PointerMoved += (_, e) => vectors.TrackPointer(e.GetPosition(vectors));
        scene.PointerExited += (_, _) => vectors.TrackPointer(new Point(-1000, -1000));
        scene.Children.Add(trigger);
        var sceneLabel = Ui.Row(7, Ui.Icon("lock", 13, Palette.Muted), Ui.Label("readOnly", 12, Palette.Muted));
        sceneLabel.HorizontalAlignment = HorizontalAlignment.Center; sceneLabel.VerticalAlignment = VerticalAlignment.Bottom;
        scene.Children.Add(sceneLabel);
        var composition = Ui.Columns("*,450", content, scene);
        composition.Margin = new Thickness(72, 24, 52, 0); composition.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(composition);
        if (_guideDone)
        {
            var done = Ui.Row(8, Ui.Icon("check", 16, Palette.Good), Ui.Label("guideDone", 12, Palette.Good));
            done.Margin = new Thickness(0, 4, 0, 0); content.Children.Add(done);
        }
        if (_notice != null) { var n = Ui.Text(_notice, 12, Palette.Bad); n.HorizontalAlignment = HorizontalAlignment.Center; content.Children.Add(n); }
        if (!_state.LoggedIn)
        {
            var guideCopy = Ui.Stack(7,
                Ui.Row(9, Ui.Icon("user", 18), Ui.Label("guide", 14, bold: true)),
                Ui.Label("guideText", 12, Palette.Muted));
            guideCopy.Margin = new Thickness(0, 0, 24, 0);
            var open = Ui.Button("openProfile", () => Navigate("profile"), true, "arrow");
            open.VerticalAlignment = VerticalAlignment.Center;
            var guide = Ui.Panel(Ui.Columns("*,auto", guideCopy, open), 22);
            guide.Width = 976; guide.HorizontalAlignment = HorizontalAlignment.Center; guide.VerticalAlignment = VerticalAlignment.Bottom;
            guide.Margin = new Thickness(0, 0, 0, 18);
            guide.BoxShadow = BoxShadows.Parse("0 12 32 0 #50070015"); grid.Children.Add(guide);
        }
        return grid;
    }
    public async Task BeginScanAsync()
    {
        if (!_state.LoggedIn || _scanView == "scanning") return;
        if (_state.LastScan != null)
        {
            _alreadyFound = true; _scanView = "results"; _page = "scan"; Render(); return;
        }
        if (PageHost.Content is Control current) await Ui.Dissolve(current);
        _scanView = "scanning"; _page = "scan"; _percent = 0; _scanPaths.Clear();
        _scanCancellation?.Dispose();
        _scanCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Render();
        try
        {
            var progress = new Progress<ScanProgress>(UpdateScanProgress);
            _state.LastScan = await new DemoScanEngine().ScanAsync(progress, _scanCancellation.Token);
            Save(); _scanView = "results"; _alreadyFound = false; Sound.Play("Error"); Render();
        }
        catch (OperationCanceledException) { _scanView = "idle"; _notice = L.Get("scanCancelled"); Render(); }
        catch (Exception) { _scanView = "idle"; _notice = L.Get("scanFailed"); Render(); }
    }
    private Control Scanning()
    {
        _scanPercent = Ui.Text($"{_percent}%", 64, Palette.Accent, true);
        _scanPhase = Ui.Label(_phase == "folders" ? "scanningFolders" : "scanningFiles", 16);
        _scanProgressBar = new ProgressBar
        {
            Minimum = 0, Maximum = 100, Value = _percent, Height = 8, CornerRadius = new CornerRadius(4),
            Foreground = Palette.Brush(Palette.Accent), Background = Palette.Brush(Palette.Raised)
        };
        _scanPath = Ui.Text(_currentPath, 12, Palette.Muted);
        var header = Ui.Columns("*,auto", Ui.Label("currentProgress", 32, bold: true),
            Ui.Button("cancel", () => _scanCancellation?.Cancel()));
        _liveJournal = Ui.Stack(10);
        var sample = _scanPaths.Count > 0 ? _scanPaths.TakeLast(6).ToArray() : new[]
        {
            @"C:\Windows\System32\drivers", @"C:\Windows\System32\config",
            @"C:\Windows\System32\en-US", @"C:\Windows\System32\drivers\acpi.sys"
        };
        foreach (var path in sample) _liveJournal.Children.Add(JournalLine(path));
        var status = Ui.Stack(16, _scanPercent, _scanPhase, _scanProgressBar,
            Ui.Label("currentPath", 12, Palette.Muted), _scanPath,
            Ui.Row(7, Ui.Icon("lock", 14, Palette.Muted), Ui.Label("readOnly", 12, Palette.Muted)));
        status.Margin = new Thickness(0, 12, 40, 0);
        var journal = Ui.Panel(Ui.Stack(20, Ui.Label("scanJournal", 16, bold: true), _liveJournal), 28);
        var body = Ui.Columns("*,*", status, journal); body.Margin = new Thickness(0, 42, 0, 0);
        var content = Ui.Stack(0, header, body); content.Margin = new Thickness(64, 40, 64, 24); return content;
    }
    private static Control JournalLine(string path)
    {
        var label = Ui.Text(path, 12, Palette.Muted); label.MaxWidth = 340; label.TextTrimming = TextTrimming.CharacterEllipsis; label.TextWrapping = TextWrapping.NoWrap;
        return Ui.Row(9, Ui.Icon("check", 14, Palette.Good), label);
    }
    private void UpdateScanProgress(ScanProgress progress)
    {
        _percent = progress.Percent; _phase = progress.Phase; _currentPath = progress.CurrentPath;
        _scanPaths.Add(progress.CurrentPath);
        if (_scanProgressBar != null) _scanProgressBar.Value = progress.Percent;
        if (_scanPercent != null) _scanPercent.Text = $"{progress.Percent}%";
        if (_scanPhase != null) _scanPhase.Text = L.Get(progress.Phase == "folders" ? "scanningFolders" : "scanningFiles");
        if (_scanPath != null) _scanPath.Text = progress.CurrentPath;
        if (_liveJournal != null)
        {
            _liveJournal.Children.Add(JournalLine(progress.CurrentPath));
            while (_liveJournal.Children.Count > 7) _liveJournal.Children.RemoveAt(0);
        }
    }
    private Control Results()
    {
        var record = _state.LastScan;
        var threats = record?.Threats.OrderByDescending(t => t.Suspicion).ToList() ?? new List<Threat>();
        var headline = Ui.Stack(8,
            Ui.Label(_alreadyFound ? "alreadyFound" : "resultTitle", 32, bold: true, type: true),
            Ui.Text(_alreadyFound ? L.Get("previousJournal") : L.Get("resultSummary", threats.Count), 16, Palette.Muted, type: true));
        var clean = Ui.Button("clean", async () => await new TemplateThreatCleaner().CleanAsync(threats), true, "spark");
        clean.Name = "CleanButton"; clean.MinWidth = 160;
        var again = Ui.Button("scanAgain", async () => await BeginScanAsync());
        again.Name = "ScanAgain";
        var actions = Ui.Row(10, again, clean); actions.VerticalAlignment = VerticalAlignment.Center;
        var top = Ui.Columns("*,auto", headline, actions);
        var journalHeader = Ui.Columns("*,auto", Ui.Row(12, Ui.Icon("alert", 20, Palette.Bad), Ui.Text(L.Get("threatCount", threats.Count), 22, Palette.Bad, true)),
            Ui.Text(L.Get("savedJournalAt", (record?.At ?? DateTimeOffset.Now).ToLocalTime().ToString("dd.MM.yyyy · HH:mm")), 12, Palette.Muted));
        journalHeader.Margin = new Thickness(0, 8, 0, 12);
        var table = new Grid { RowDefinitions = new RowDefinitions("42,*,auto"), Margin = new Thickness(0, 22, 0, 0) };
        var tableHeading = Ui.Columns("190,*,180", Ui.Label("type", 12, Palette.Muted), Ui.Label("filePath", 12, Palette.Muted), Ui.Label("suspicion", 12, Palette.Muted));
        tableHeading.Margin = new Thickness(20, 0, 20, 0); tableHeading.VerticalAlignment = VerticalAlignment.Center; table.Children.Add(tableHeading);
        var rows = Ui.Stack(0);
        foreach (var threat in threats)
        {
            var path = Ui.Text(threat.FilePath, 12, Palette.Muted); path.TextTrimming = TextTrimming.CharacterEllipsis; path.TextWrapping = TextWrapping.NoWrap; path.VerticalAlignment = VerticalAlignment.Center;
            ToolTip.SetTip(path, threat.FilePath);
            var pct = Ui.Text($"{threat.Suspicion}%", 14, Palette.Bad, true); pct.VerticalAlignment = VerticalAlignment.Center;
            var bar = new Border
            {
                Height = 4, Width = 84, VerticalAlignment = VerticalAlignment.Center, Background = Palette.Brush(Palette.Raised), CornerRadius = new CornerRadius(2),
                Child = new Border { Width = 84 * threat.Suspicion / 100d, Height = 4, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = Palette.Brush(Palette.Bad) }
            };
            var type = Ui.Text(ThreatType(threat.Type), 14); type.VerticalAlignment = VerticalAlignment.Center;
            var suspicion = Ui.Columns("100,*", bar, pct);
            var row = Ui.Columns("190,*,180", type, path, suspicion);
            row.Height = 51; row.Margin = new Thickness(20, 0, 20, 0);
            var wrap = new Border { Child = row, Background = Palette.Brush(rows.Children.Count % 2 == 0 ? Palette.Surface : Palette.Background) };
            rows.Children.Add(wrap);
        }
        var scroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1); table.Children.Add(scroll);
        var journalContent = new ScrollViewer { MaxHeight = 130, Content = Ui.Stack(7, (record?.Journal ?? new()).Select(JournalText).Where(p => p != null).Select(p => (Control)Ui.Text(p!, 12, Palette.Muted)).ToArray()) };
        var journalButton = Ui.Button("scanJournal", () => { _showJournal = !_showJournal; Render(false); }, false, "folder");
        journalButton.Name = "JournalToggle"; journalButton.HorizontalAlignment = HorizontalAlignment.Stretch; journalButton.HorizontalContentAlignment = HorizontalAlignment.Left; journalButton.Margin = new Thickness(0, 10, 0, 0);
        var journal = Ui.Stack(12, journalButton);
        if (_showJournal) journal.Children.Add(Ui.Panel(journalContent, 18));
        Grid.SetRow(journal, 2); table.Children.Add(journal);
        var layout = new Grid { RowDefinitions = new RowDefinitions("auto,auto,*"), Margin = new Thickness(48, 34, 48, 10) };
        layout.Children.Add(top); Grid.SetRow(journalHeader, 1); layout.Children.Add(journalHeader);
        Grid.SetRow(table, 2); layout.Children.Add(table);
        return layout;
    }
    private static string ThreatType(string type) => L.Get(type switch
    {
        "Trojan" => "threatTrojan", "Spyware" => "threatSpyware", "Adware" => "threatAdware", "Riskware" => "threatRiskware", _ => "threatHeuristic"
    });
    private static string? JournalText(string token)
    {
        var parts = token.Split('|', 2);
        return parts[0] switch
        {
            "scan.started" => L.Get("journalStarted"),
            "folders.enumerated" => L.Get("journalFolders", parts.ElementAtOrDefault(1) ?? "0"),
            "files.enumerated" => L.Get("journalFiles", parts.ElementAtOrDefault(1) ?? "0"),
            "threats.found" => L.Get("journalThreats", parts.ElementAtOrDefault(1) ?? "0"),
            "scan.completed" => L.Get("journalCompleted"),
            _ => null
        };
    }
    private Control Settings()
    {
        var header = Ui.Stack(8, Ui.Label("settingsTitle", 36, bold: true), Ui.Label("settingsSubtitle", 16, Palette.Muted));
        var navigation = Ui.Stack(8);
        navigation.Margin = new Thickness(0, 0, 28, 0);
        foreach (var (key, category, icon) in new[] { ("scanLogic", "logic", "settings"), ("customization", "colours", "palette") })
        {
            var destination = category;
            var b = Ui.Button(key, () => ShowSettings(destination), _settingsPage == category, icon);
            b.Name = "Settings_" + category; b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Left;
            if (_settingsPage != category) b.Background = Brushes.Transparent;
            navigation.Children.Add(b);
        }
        Control detail = _settingsPage == "logic" ? LogicSettings() : ColourSettings();
        var body = Ui.Columns("230,*", navigation, detail); body.Margin = new Thickness(0, 30, 0, 0);
        var layout = new Grid { RowDefinitions = new RowDefinitions("auto,*,auto"), Margin = new Thickness(48, 30, 48, 18) };
        layout.Children.Add(header); Grid.SetRow(body, 1); layout.Children.Add(body);
        var saved = Ui.Row(8, Ui.Icon("check", 14, Palette.Good), Ui.Label("settingsSaved", 12, Palette.Muted));
        saved.Margin = new Thickness(230, 20, 0, 0); Grid.SetRow(saved, 2); layout.Children.Add(saved);
        return layout;
    }
    private Control LogicSettings()
    {
        return Ui.Panel(Ui.Stack(0,
            SettingRow("scanSystem", true, true, null),
            SettingRow("automaticUpdates", _state.AutomaticUpdates, false, value => { _state.AutomaticUpdates = value; Save(); }),
            SettingRow("tray", true, true, null),
            SettingRow("gamingMode", _state.GamingMode, false, value => { _state.GamingMode = value; Save(); }),
            SettingRow("theme", _state.LightTheme, false, value => { _state.LightTheme = value; Save(); Render(false); })), 26);
    }
    private Control SettingRow(string key, bool enabled, bool locked, Action<bool>? changed)
    {
        var help = new Button
        {
            Content = Ui.Icon("help", 16, Palette.Muted), Background = Brushes.Transparent,
            Padding = new Thickness(5), Width = 28, Height = 28, MinHeight = 28,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(help, L.Get(key + "Help"));
        help.PointerEntered += (_, _) => Sound.Play("Hover");
        help.Click += (_, _) => Sound.Play("Click");
        Avalonia.Automation.AutomationProperties.SetName(help, L.Get(key + "Help"));
        var title = Ui.Label(key, 14, bold: true); title.VerticalAlignment = VerticalAlignment.Center;
        var labels = Ui.Stack(5, Ui.Row(5, title, help), Ui.Label(key + "Detail", 12, Palette.Muted));
        var toggle = new ToggleSwitch
        {
            Name = "Toggle_" + key, IsChecked = enabled, IsEnabled = !locked,
            OnContent = "", OffContent = "", MinWidth = 46, Width = 56, VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(toggle, L.Get(locked ? "locked" : key + "Help"));
        Avalonia.Automation.AutomationProperties.SetName(toggle, L.Get(key));
        toggle.IsCheckedChanged += (_, _) => { Sound.Play("Click"); changed?.Invoke(toggle.IsChecked == true); };
        toggle.PointerEntered += (_, _) => Sound.Play("Hover");
        var row = Ui.Columns("*,66", labels, toggle); row.Height = 86; return row;
    }
    private Control ColourSettings()
    {
        var presets = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
        var names = new[] { "Default", "Arctic", "Sunset" };
        var swatches = new[] { "#FF4D58", "#79D8EC", "#F3AB8F" };
        var grounds = new[] { "#050506", "#162732", "#32202A" };
        for (var i = 0; i < names.Length; i++)
        {
            var name = names[i];
            var preview = new ThemeScene(grounds[i], swatches[i]) { Height = 124 };
            var label = Ui.Label("preset" + name, 12, _state.Preset == name ? Palette.Accent : Palette.Text, _state.Preset == name);
            var selected = Ui.Icon(_state.Preset == name ? "check" : "palette", 14, _state.Preset == name ? Palette.Accent : Palette.Muted);
            var legend = Ui.Columns("*,auto", label, selected); legend.Margin = new Thickness(6, 2, 6, 3);
            var content = Ui.Stack(12, preview, legend);
            var b = Ui.Button("preset" + name, () => { Palette.Preset(_state, name); Save(); Render(false); });
            b.Content = content; b.Padding = new Thickness(10); b.Background = Palette.Brush(_state.Preset == name ? Palette.Raised : Palette.Surface);
            b.Name = "Preset_" + name; b.Margin = new Thickness(i == 0 ? 0 : 6, 0, i == names.Length - 1 ? 0 : 6, 0);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch; Grid.SetColumn(b, i); presets.Children.Add(b);
        }
        var pickers = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("auto,auto") };
        var colours = new[] { ("background", _state.Background), ("accent", _state.Accent), ("text", _state.Text), ("surface", _state.Surface) };
        for (var i = 0; i < colours.Length; i++)
        {
            var (key, colour) = colours[i];
            var hexLabel = Ui.Text(colour.ToUpperInvariant(), 12, Palette.Muted);
            var picker = new ColorPicker
            {
                Color = Color.Parse(colour), Width = 68, Height = 34,
                IsAlphaEnabled = false, IsAlphaVisible = false,
                IsColorModelVisible = false, IsColorComponentsVisible = false,
                IsColorPaletteVisible = false, IsAccentColorsVisible = false,
                IsHexInputVisible = true
            };
            picker.Name = "Colour_" + key;
            Avalonia.Automation.AutomationProperties.SetName(picker, L.Get(key));
            picker.ColorChanged += (_, e) =>
            {
                var hex = $"#{e.NewColor.R:X2}{e.NewColor.G:X2}{e.NewColor.B:X2}";
                switch (key)
                {
                    case "background": _state.Background = hex; break;
                    case "accent": _state.Accent = hex; break;
                    case "text": _state.Text = hex; break;
                    case "surface": _state.Surface = hex; break;
                }
                _state.Preset = "Custom"; _state.LightTheme = false; Save();
                hexLabel.Text = hex;
                // Update the live surface without destroying the open colour picker.
                Palette.Apply(_state); RefreshGlass();
                Frame.InvalidateVisual();
            };
            var labels = Ui.Stack(3, Ui.Label(key, 14, bold: true), hexLabel);
            var tile = Ui.Panel(Ui.Columns("*,auto", labels, picker), 12);
            tile.Margin = new Thickness(i % 2 == 0 ? 0 : 7, 0, i % 2 == 0 ? 7 : 0, 12);
            Grid.SetColumn(tile, i % 2); Grid.SetRow(tile, i / 2); pickers.Children.Add(tile);
        }
        var contentPanel = Ui.Stack(8,
            Ui.Label("presets", 22, bold: true), Ui.Label("presetsText", 12, Palette.Muted), presets,
            Ui.Label("customColours", 16, bold: true), Ui.Label("customColoursText", 12, Palette.Muted), pickers);
        return new ScrollViewer { Content = contentPanel };
    }
}
