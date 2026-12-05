using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Path = Avalonia.Controls.Shapes.Path;

namespace MendCore;

public class MendApplication : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://MendCore/"))
        { Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml") });
        Styles.Add(new Style(x => x.OfType<Window>())
        {
            Setters =
            {
                new Setter(TemplatedControl.FontFamilyProperty, new FontFamily("avares://MendCore/Assets/Fonts#Manrope")),
                new Setter(TemplatedControl.FontSizeProperty, 14d)
            }
        });
        Styles.Add(new Style(x => x.OfType<Button>())
        {
            Setters =
            {
                new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(9)),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(18, 12)),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand)),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.SemiBold)
            }
        });
        Styles.Add(new Style(x => x.OfType<TextBox>())
        {
            Setters =
            {
                new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(9)),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(15, 14)),
                new Setter(TemplatedControl.MinHeightProperty, 48d)
            }
        });
        foreach (var state in new[] { ":pointerover", ":pressed", ":disabled" })
            Styles.Add(new Style(x => x.OfType<Button>().Class("scan-orb").Class(state).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
            {
                Setters = { new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Brushes.Transparent) }
            });
        // The shared accent also reaches Fluent primitives, focus rings and colour pickers.
        Resources["SystemAccentColor"] = Color.Parse("#FF4D58");
    }
}

public static class Palette
{
    public static string Background = "#050506";
    public static string Surface = "#131315";
    public static string Text = "#F6F3F3";
    public static string Accent = "#FF4D58";
    public static bool Light;
    private static readonly SolidColorBrush BackgroundBrush = new(Color.Parse("#050506"));
    private static readonly SolidColorBrush SurfaceBrush = new(Color.Parse("#131315"));
    private static readonly SolidColorBrush TextBrush = new(Color.Parse("#F6F3F3"));
    private static readonly SolidColorBrush AccentBrush = new(Color.Parse("#FF4D58"));
    private static readonly SolidColorBrush MutedBrush = new(Color.Parse("#ABA6AA"));
    private static readonly SolidColorBrush RaisedBrush = new(Color.Parse("#222225"));
    private static readonly SolidColorBrush GoodBrush = new(Color.Parse("#A3DCC9"));
    private static readonly SolidColorBrush BadBrush = new(Color.Parse("#FF9EAE"));
    private static readonly SolidColorBrush AccentInkBrush = new(Color.Parse("#180407"));
    public static readonly LinearGradientBrush ActionBrush = (LinearGradientBrush)Ui.Gradient("#FF4D58", "#ED4551");
    public static string Muted => Light ? "#62595E" : "#ABA6AA";
    public static string Raised => Light ? "#E9E3E5" : "#222225";
    public static string Good => Light ? "#216D57" : "#A3DCC9";
    public static string Bad => Light ? "#A42E4A" : "#FF9EAE";
    public static string AccentInk => Light ? "#FFFFFF" : "#180407";
    public static IBrush Brush(string value)
    {
        if (value == Background) return BackgroundBrush;
        if (value == Surface) return SurfaceBrush;
        if (value == Text) return TextBrush;
        if (value == Accent) return AccentBrush;
        if (value == Muted) return MutedBrush;
        if (value == Raised) return RaisedBrush;
        if (value == Good) return GoodBrush;
        if (value == Bad) return BadBrush;
        if (value == AccentInk) return AccentInkBrush;
        return new SolidColorBrush(Color.Parse(value));
    }
    public static void Apply(UserState state)
    {
        Light = state.LightTheme;
        if (Light)
        {
            Background = "#F5F1F2"; Surface = "#FFFFFF"; Text = "#251D21"; Accent = "#B52238";
        }
        else
        {
            Background = Valid(state.Background, "#050506");
            Surface = Valid(state.Surface, "#131315");
            Text = Valid(state.Text, "#F6F3F3");
            Accent = Valid(state.Accent, "#FF4D58");
        }
        // Shared mutable brushes are the live theme tokens: open flyouts remain intact.
        BackgroundBrush.Color = Color.Parse(Background); SurfaceBrush.Color = Color.Parse(Surface);
        TextBrush.Color = Color.Parse(Text); AccentBrush.Color = Color.Parse(Accent);
        MutedBrush.Color = Color.Parse(Muted); RaisedBrush.Color = Color.Parse(Raised);
        GoodBrush.Color = Color.Parse(Good); BadBrush.Color = Color.Parse(Bad);
        AccentInkBrush.Color = Color.Parse(AccentInk);
        var action = Color.Parse(Accent);
        ActionBrush.GradientStops[0].Color = action;
        ActionBrush.GradientStops[1].Color = Color.FromRgb((byte)(action.R * .93), (byte)(action.G * .9), (byte)(action.B * .93));
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = Light ? ThemeVariant.Light : ThemeVariant.Dark;
            app.Resources["SystemAccentColor"] = Color.Parse(Accent);
        }
    }
    private static string Valid(string value, string fallback) => Color.TryParse(value, out _) ? value : fallback;
    public static void Preset(UserState state, string name)
    {
        state.LightTheme = false;
        state.Preset = name;
        (state.Background, state.Surface, state.Accent, state.Text) = name switch
        {
            "Arctic" => ("#0D1820", "#162732", "#79D8EC", "#EDF9FC"),
            "Sunset" => ("#21131C", "#32202A", "#F3AB8F", "#FFF3EF"),
            _ => ("#050506", "#131315", "#FF4D58", "#F6F3F3")
        };
        Apply(state);
    }
}

public static class Ui
{
    public static bool ReducedMotion { get; set; }
    public static bool TypewriterLabels { get; set; }
    public static TextBlock Text(string text, double size = 14, string? colour = null, bool bold = false, bool? type = null)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, Foreground = Palette.Brush(colour ?? Palette.Text),
            FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
            TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.4
        };
        if ((type ?? TypewriterLabels) && !ReducedMotion)
        {
            t.AttachedToVisualTree += (_, _) => Typewrite(t, text);
        }
        return t;
    }
    public static TextBlock Label(string key, double size = 14, string? colour = null, bool bold = false, bool? type = null)
        => Text(L.Get(key), size, colour, bold, type);
    public static void Typewrite(TextBlock target, string text)
    {
        if (ReducedMotion) { target.Text = text; return; }
        var position = 0;
        target.Text = "";
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(9) };
        timer.Tick += (_, _) =>
        {
            if (!target.IsAttachedToVisualTree()) { timer.Stop(); return; }
            position = Math.Min(text.Length, position + (text.Length > 180 ? 3 : 1));
            target.Text = text[..position];
            if (position == text.Length) timer.Stop();
        };
        timer.Start();
    }
    public static StackPanel Stack(double spacing = 12, params Control[] children)
    {
        var panel = new StackPanel { Spacing = spacing };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
    public static StackPanel Row(double spacing = 12, params Control[] children)
    {
        var panel = Stack(spacing, children); panel.Orientation = Orientation.Horizontal; return panel;
    }
    public static Border Panel(Control child, double padding = 24, string? colour = null, double radius = 16)
        => new() { Child = child, Padding = new Thickness(padding), Background = Palette.Brush(colour ?? Palette.Surface), CornerRadius = new CornerRadius(radius),
            BoxShadow = BoxShadows.Parse("0 12 28 0 #24000000") };
    public static IBrush Gradient(string start, string end)
        => new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops { new(Color.Parse(start), 0), new(Color.Parse(end), 1) } };
    public static Button Button(string key, Action action, bool primary = false, string? icon = null)
    {
        Control content = Label(key, 14, primary ? Palette.AccentInk : Palette.Text, true);
        if (icon != null) content = Row(10, Icon(icon, 18, primary ? Palette.AccentInk : Palette.Text), content);
        var b = new Button
        {
            Content = content, Background = Palette.Brush(primary ? Palette.Accent : Palette.Raised),
            Foreground = Palette.Brush(primary ? Palette.AccentInk : Palette.Text),
            HorizontalContentAlignment = HorizontalAlignment.Center, MinHeight = 46,
            RenderTransformOrigin = RelativePoint.Center, RenderTransform = new ScaleTransform(1, 1)
        };
        if (primary) b.Background = Palette.ActionBrush;
        b.Click += (_, _) => { Sound.Play("Click"); action(); };
        b.PointerEntered += (_, _) => { Sound.Play("Hover"); b.Opacity = .86; Scale(b, 1.025); };
        b.PointerExited += (_, _) => { b.Opacity = 1; Scale(b, 1); };
        b.Transitions = new Transitions
        {
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(150) }
        };
        return b;
    }
    private static void Scale(Control control, double scale)
    {
        if (ReducedMotion) return;
        if (control.RenderTransform is ScaleTransform transform)
        {
            transform.Transitions ??= new Transitions
            {
                new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new BackEaseOut() },
                new DoubleTransition { Property = ScaleTransform.ScaleYProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new BackEaseOut() }
            };
            transform.ScaleX = transform.ScaleY = scale;
        }
    }
    public static Control Icon(string name, double size = 22, string? colour = null)
    {
        // Lucide's ISC-licensed 24-unit paths. Original SVGs and licence are bundled.
        var data = name switch
        {
            "settings" => "M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z M15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0",
            "user" => "M20 21v-2a7 7 0 0 0-14 0v2 M16 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0",
            "arrow" => "M5 12h14 M12 5l7 7-7 7",
            "folder" => "M3 7V4h6l3 3h9v13H3Z",
            "check" => "M5 12l4 4L19 6",
            "spark" => "M12 3l2.5 6.5L21 12l-6.5 2.5L12 21l-2.5-6.5L3 12l6.5-2.5Z",
            "lock" => "M7 10V7a5 5 0 0 1 10 0v3 M5 10h14v11H5Z M12 14v3",
            "clock" => "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0 M12 6v6l4 2",
            "alert" => "M12 3 2 21h20Z M12 9v5 M12 17v1",
            "palette" => "M12 3a9 9 0 1 0 0 18h2a2 2 0 0 0 0-4h-1a1.5 1.5 0 0 1 0-3h3a5 5 0 0 0 0-10Z M7 10h.01 M10 7h.01 M15 7h.01",
            "help" => "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0 M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3 M12 17h.01",
            _ => "M12 22s8-4 8-11V5l-8-3-8 3v6c0 7 8 11 8 11Z M8 11l3 3 5-5"
        };
        return new Viewbox
        {
            Width = size, Height = size, Stretch = Stretch.Uniform,
            Child = new Path { Data = Geometry.Parse(data), Stroke = Palette.Brush(colour ?? Palette.Accent), StrokeThickness = 1.7, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Width = 24, Height = 24 }
        };
    }
    public static async Task Enter(Control target)
    {
        if (ReducedMotion) return;
        target.RenderTransform = new TranslateTransform();
        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(340), Easing = new BackEaseOut(),
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Visual.OpacityProperty, 0d), new Setter(TranslateTransform.YProperty, 12d) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Visual.OpacityProperty, 1d), new Setter(TranslateTransform.YProperty, 0d) } }
            }
        };
        try { await animation.RunAsync(target); } catch (OperationCanceledException) { }
    }
    public static async Task Dissolve(Control target)
    {
        if (ReducedMotion) return;
        var a = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(240),
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(Visual.OpacityProperty, 1d) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(Visual.OpacityProperty, 0d) } }
            }
        };
        try { await a.RunAsync(target); } catch (OperationCanceledException) { }
    }
    public static Grid Columns(string definitions, params Control[] children)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(definitions) };
        for (var i = 0; i < children.Length; i++) { Grid.SetColumn(children[i], i); g.Children.Add(children[i]); }
        return g;
    }
}

/// <summary>Shared frameless, draggable, resizable glass shell for both executables.</summary>
public class GlassWindow : Window
{
    protected readonly Border Shell;
    protected readonly Grid Frame;
    protected readonly ContentControl PageHost = new();
    protected readonly Grid Header = new() { Height = 76, ColumnDefinitions = new ColumnDefinitions("150,*,220") };
    protected double DesignWidth;
    protected double DesignHeight;
    protected Action? LanguageChanged;
    public double TiltX { get; private set; }
    public double TiltY { get; private set; }
    /// <summary>Orthographic projection of X/Y rotation; low amplitude keeps controls stable.
    /// The shield uses perspective projection and deeper parallax on the same pointer vector.</summary>
    protected void EnableParallax()
    {
        var transform = new MatrixTransform();
        Frame.RenderTransformOrigin = RelativePoint.Center;
        Frame.RenderTransform = transform;
        double targetX = 0, targetY = 0;
        var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        clock.Tick += (_, _) =>
        {
            TiltX += (targetX - TiltX) * .14; TiltY += (targetY - TiltY) * .14;
            var ax = TiltY * .027; var ay = -TiltX * .027;
            transform.Matrix = new Matrix(Math.Cos(ay), Math.Sin(ax) * Math.Sin(ay), 0, Math.Cos(ax), TiltX * 2, TiltY * 2);
            DepthPointer.Set(TiltX, TiltY);
            if (Math.Abs(targetX - TiltX) + Math.Abs(targetY - TiltY) < .001) clock.Stop();
        };
        PointerMoved += (_, e) =>
        {
            if (Ui.ReducedMotion) return;
            var p = e.GetPosition(this);
            targetX = Math.Clamp(p.X / Math.Max(1, Bounds.Width) * 2 - 1, -1, 1);
            targetY = Math.Clamp(p.Y / Math.Max(1, Bounds.Height) * 2 - 1, -1, 1);
            clock.Start();
        };
        PointerExited += (_, _) => { targetX = targetY = 0; clock.Start(); };
        Closed += (_, _) => { clock.Stop(); DepthPointer.Set(0, 0); };
    }
    public GlassWindow(double width, double height)
    {
        DesignWidth = Width = width; DesignHeight = Height = height;
        MinWidth = width * .72; MinHeight = height * .72;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SystemDecorations = SystemDecorations.None; CanResize = true;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Mica, WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        ExtendClientAreaToDecorationsHint = true;
        Frame = new Grid { RowDefinitions = new RowDefinitions("76,*"), Width = width, Height = height };
        Grid.SetRow(PageHost, 1); Frame.Children.Add(Header); Frame.Children.Add(PageHost);
        Shell = new Border { CornerRadius = new CornerRadius(24), ClipToBounds = true, Child = new Viewbox { Child = Frame, Stretch = Stretch.Uniform } };
        Content = Shell; RefreshGlass(); RefreshChrome();
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || WindowState != WindowState.Normal) return;
            var p = e.GetPosition(this); const double edge = 7;
            WindowEdge? direction = p.X < edge ? (p.Y < edge ? WindowEdge.NorthWest : p.Y > Bounds.Height - edge ? WindowEdge.SouthWest : WindowEdge.West)
                : p.X > Bounds.Width - edge ? (p.Y < edge ? WindowEdge.NorthEast : p.Y > Bounds.Height - edge ? WindowEdge.SouthEast : WindowEdge.East)
                : p.Y < edge ? WindowEdge.North : p.Y > Bounds.Height - edge ? WindowEdge.South : null;
            if (direction.HasValue) BeginResizeDrag(direction.Value, e);
        };
        try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://MendCore/Assets/mend-shield.ico"))); } catch (FileNotFoundException) { }
    }
    protected void RefreshGlass()
    {
        var bg = Color.Parse(Palette.Background);
        Shell.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.FromArgb(252, bg.R, bg.G, bg.B), 0),
                new GradientStop(Color.FromArgb(244, bg.R, bg.G, bg.B), .7),
                new GradientStop(Palette.Light ? Color.Parse("#F1E7EB") : Color.Parse(Palette.Surface), 1)
            }
        };
        Shell.BoxShadow = BoxShadows.Parse("0 14 48 0 #80000000");
    }
    protected void RefreshChrome(Control? middle = null, Control? right = null)
    {
        Header.Children.Clear();
        var drag = new Border { Background = Brushes.Transparent, Height = 76 };
        Grid.SetColumnSpan(drag, 3);
        drag.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else BeginMoveDrag(e);
        };
        Header.Children.Add(drag);
        var lights = Ui.Row(9);
        lights.Margin = new Thickness(28, 0, 0, 0); lights.VerticalAlignment = VerticalAlignment.Center;
        var colours = new[] { "#F07886", "#E6BD67", "#86C5A3" };
        var keys = new[] { "close", "minimise", "maximise" };
        for (var i = 0; i < 3; i++)
        {
            var index = i;
            var b = new Button
            {
                Width = 13, Height = 13, MinWidth = 13, MinHeight = 13, Padding = new Thickness(0),
                Background = Palette.Brush(colours[i]), CornerRadius = new CornerRadius(7),
                VerticalAlignment = VerticalAlignment.Center
            };
            ToolTip.SetTip(b, L.Get(keys[i]));
            Avalonia.Automation.AutomationProperties.SetName(b, L.Get(keys[i]));
            b.Click += (_, _) =>
            {
                Sound.Play("Click");
                if (index == 0) Close();
                else if (index == 1) WindowState = WindowState.Minimized;
                else WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };
            b.PointerEntered += (_, _) => { Sound.Play("Hover"); b.Opacity = .8; };
            b.PointerExited += (_, _) => b.Opacity = 1;
            lights.Children.Add(b);
        }
        Header.Children.Add(lights);
        if (middle != null) { Grid.SetColumn(middle, 1); Header.Children.Add(middle); }
        var r = right ?? LanguageSwitch();
        Grid.SetColumn(r, 2); Header.Children.Add(r);
    }
    protected Control LanguageSwitch()
    {
        var b = Ui.Button(L.Language == "ru" ? "ru" : "en", () =>
        {
            L.Language = L.Language == "ru" ? "en" : "ru";
            LanguageChanged?.Invoke();
        });
        b.Background = Brushes.Transparent; b.Padding = new Thickness(12, 9); b.MinHeight = 36;
        b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Center;
        b.Margin = new Thickness(0, 0, 24, 0);
        ToolTip.SetTip(b, L.Get("language") + " · Русский / English");
        return b;
    }
    protected void SetPage(Control content, bool animate = true)
    {
        PageHost.Content = content;
        if (animate) Dispatcher.UIThread.Post(async () => await Ui.Enter(content), DispatcherPriority.Loaded);
    }
    protected async Task ResizeSmooth(double width, double height)
    {
        if (Ui.ReducedMotion) { Width = width; Height = height; return; }
        var startWidth = Width; var startHeight = Height;
        var started = DateTime.UtcNow;
        var completion = new TaskCompletionSource();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            var t = Math.Min(1, (DateTime.UtcNow - started).TotalMilliseconds / 420);
            var ease = 1 - Math.Pow(1 - t, 3);
            Width = startWidth + (width - startWidth) * ease;
            Height = startHeight + (height - startHeight) * ease;
            if (t >= 1) { timer.Stop(); completion.SetResult(); }
        };
        MinWidth = Math.Min(MinWidth, width * .8); MinHeight = Math.Min(MinHeight, height * .8);
        timer.Start(); await completion.Task;
    }
}

/// <summary>Live vector field. Lines are bent away from the pointer using quadratic geometry.</summary>
public sealed class VectorField : Control
{
    private readonly DispatcherTimer _timer;
    private readonly (double X, double Y, double Speed)[] _points;
    private double _time;
    private Point _cursor = new(-1000, -1000);
    public void TrackPointer(Point point) { _cursor = point; InvalidateVisual(); }
    public VectorField()
    {
        IsHitTestVisible = true;
        var r = new Random(67);
        _points = Enumerable.Range(0, 34).Select(_ => (r.NextDouble(), r.NextDouble(), .2 + r.NextDouble() * .5)).ToArray();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => { _time += .012; InvalidateVisual(); };
        AttachedToVisualTree += (_, _) => { if (!Ui.ReducedMotion) _timer.Start(); };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
        PointerMoved += (_, e) => { _cursor = e.GetPosition(this); InvalidateVisual(); };
        PointerExited += (_, _) => _cursor = new Point(-1000, -1000);
    }
    public override void Render(DrawingContext context)
    {
        var nodes = _points.Select(p => new Point(((p.X + _time * p.Speed * .04) % 1) * Bounds.Width, ((p.Y + Math.Sin(_time * p.Speed) * .025 + 1) % 1) * Bounds.Height)).ToArray();
        var c = Color.Parse(Palette.Accent);
        foreach (var (point, i) in nodes.Select((p, i) => (p, i)))
        {
            context.DrawEllipse(new SolidColorBrush(Color.FromArgb(65, c.R, c.G, c.B)), null, point, 2, 2);
            for (var j = i + 1; j < nodes.Length; j++)
            {
                var other = nodes[j]; var distance = new Vector(point.X - other.X, point.Y - other.Y).Length;
                if (distance > 170) continue;
                var mid = new Point((point.X + other.X) / 2, (point.Y + other.Y) / 2);
                var away = new Vector(mid.X - _cursor.X, mid.Y - _cursor.Y); var length = away.Length;
                if (length < 180 && length > 1) mid += away / length * ((180 - length) * .65);
                var geo = new StreamGeometry();
                using (var path = geo.Open())
                { path.BeginFigure(point, false); path.QuadraticBezierTo(mid, other); path.EndFigure(false); }
                context.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(30 * (1 - distance / 180)), c.R, c.G, c.B)), 1), geo);
            }
        }
    }
}

public static class DepthPointer
{
    public static double X { get; private set; }
    public static double Y { get; private set; }
    public static event Action? Changed;
    public static void Set(double x, double y) { X = x; Y = y; Changed?.Invoke(); }
}

/// <summary>Original faceted shield: projected 3D vertices, separate rim/body/check depths.</summary>
public sealed class ShieldOrbit : Control
{
    public ShieldOrbit()
    {
        AttachedToVisualTree += (_, _) => DepthPointer.Changed += InvalidateVisual;
        DetachedFromVisualTree += (_, _) => DepthPointer.Changed -= InvalidateVisual;
    }
    public override void Render(DrawingContext context)
    {
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = Math.Min(Bounds.Width, Bounds.Height) * .44;
        var accent = Color.Parse(Palette.Accent);
        SolidColorBrush Alpha(byte a) => new(Color.FromArgb(a, accent.R, accent.G, accent.B));
        for (var i = 24; i > 0; i--)
        {
            var r = radius * (.55 + i * .026);
            context.DrawEllipse(Alpha((byte)(Palette.Light ? 1 : 2)), null, centre + new Vector(0, 24), r, r * .8);
        }
        var angleY = -.22 + DepthPointer.X * .22;
        var angleX = -.12 - DepthPointer.Y * .16;
        Point Project(double x, double y, double z)
        {
            var rx = x * Math.Cos(angleY) + z * Math.Sin(angleY);
            var rz = -x * Math.Sin(angleY) + z * Math.Cos(angleY);
            var ry = y * Math.Cos(angleX) - rz * Math.Sin(angleX);
            rz = y * Math.Sin(angleX) + rz * Math.Cos(angleX);
            var perspective = 4 / (4 - rz);
            return centre + new Vector(rx * radius * perspective, ry * radius * perspective);
        }
        Geometry Poly((double X, double Y)[] pts, double z)
        {
            var g = new StreamGeometry();
            using var p = g.Open();
            p.BeginFigure(Project(pts[0].X, pts[0].Y, z), true);
            foreach (var v in pts.Skip(1)) p.LineTo(Project(v.X, v.Y, z));
            p.EndFigure(true); return g;
        }
        // Orbit belongs to the scan trigger, not the reading area.
        for (var ring = 0; ring < 2; ring++)
        {
            var g = new StreamGeometry();
            using (var p = g.Open())
            {
                for (var j = 0; j <= 96; j++)
                {
                    var a = j * Math.PI / 48;
                    var v = Project(Math.Cos(a) * (1.04 + ring * .13), Math.Sin(a) * (1.04 + ring * .13), -.6);
                    if (j == 0) p.BeginFigure(v, false); else p.LineTo(v);
                }
                p.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(Alpha((byte)(ring == 0 ? 48 : 20)), 1), g);
        }
        (double X, double Y)[] outline = { (0, -.84), (.65, -.57), (.61, .12), (.43, .48), (0, .82), (-.43, .48), (-.61, .12), (-.65, -.57) };
        var rear = Poly(outline, -.18); var front = Poly(outline, .07);
        context.DrawGeometry(Ui.Gradient("#410A13", Palette.Accent), null, rear);
        for (var i = 0; i < outline.Length; i++)
        {
            var a = outline[i]; var b = outline[(i + 1) % outline.Length];
            var g = new StreamGeometry();
            using (var p = g.Open())
            {
                p.BeginFigure(Project(a.X, a.Y, -.18), true); p.LineTo(Project(b.X, b.Y, -.18));
                p.LineTo(Project(b.X, b.Y, .07)); p.LineTo(Project(a.X, a.Y, .07)); p.EndFigure(true);
            }
            context.DrawGeometry(Ui.Gradient(Palette.Accent, "#410A13"), null, g);
        }
        context.DrawGeometry(Ui.Gradient(Palette.Light ? "#E1D4D8" : "#3D3439", Palette.Light ? "#F8F2F4" : "#08090C"), new Pen(Alpha(190), 1.4), front);
        context.DrawGeometry(Ui.Gradient(Palette.Light ? "#CFB9C2" : "#53414A", Palette.Light ? "#E7DADF" : "#151419"), null,
            Poly(new[] { outline[0], outline[1], outline[2], (0d, .28) }, .078));
        context.DrawGeometry(Ui.Gradient(Palette.Light ? "#F8F2F4" : "#252328", Palette.Light ? "#E3D6DC" : "#0B0B0D"), null,
            Poly(new[] { outline[0], (0d, .28), outline[6], outline[7] }, .08));
        context.DrawGeometry(Alpha(35), null, Poly(new[] { outline[2], outline[3], outline[4], (0d, .28) }, .085));
        var check = new StreamGeometry();
        using (var p = check.Open())
        {
            p.BeginFigure(Project(-.26, -.08, .16), false); p.LineTo(Project(-.05, .14, .16));
            p.LineTo(Project(.32, -.24, .16)); p.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(Alpha(28), 18, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), check);
        context.DrawGeometry(null, new Pen(Palette.Brush(Palette.Accent), 5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), check);
        var dot = Project(.82, -.64, -.4);
        context.DrawEllipse(Alpha(32), null, dot, 10, 10);
        context.DrawEllipse(Palette.Brush(Palette.Accent), null, dot, 3, 3);
    }
}

/// <summary>Theme previews are miniature product compositions, not colour swatches.</summary>
public sealed class ThemeScene(string ground, string accent) : Control
{
    public override void Render(DrawingContext c)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        c.FillRectangle(Ui.Gradient(ground, "#080809"), new Rect(0, 0, w, h), 10);
        var a = Color.Parse(accent);
        for (var i = 18; i > 0; i--)
            c.DrawEllipse(new SolidColorBrush(Color.FromArgb(3, a.R, a.G, a.B)), null, new Point(w * .74, h * .58), i * 3, i * 2.5);
        var muted = new SolidColorBrush(Color.FromArgb(75, 230, 225, 230));
        var line = new SolidColorBrush(Color.FromArgb(25, 240, 230, 235));
        c.FillRectangle(line, new Rect(8, 8, w - 16, 16), 4);
        for (var i = 0; i < 3; i++) c.DrawEllipse(i == 0 ? new SolidColorBrush(a) : muted, null, new Point(16 + 6 * i, 16), 1.5, 1.5);
        c.FillRectangle(muted, new Rect(15, 40, w * .28, 5), 2);
        c.FillRectangle(line, new Rect(15, 52, w * .32, 3), 1);
        c.FillRectangle(line, new Rect(15, 59, w * .24, 3), 1);
        c.FillRectangle(new SolidColorBrush(a), new Rect(15, h - 30, w * .25, 10), 3);
        var g = Geometry.Parse("M12 22s8-4 8-11V5l-8-3-8 3v6c0 7 8 11 8 11Z M8 11l3 3 5-5");
        var s = h * .027;
        using (c.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(w * .72 - 12 * s, h * .58 - 12 * s)))
            c.DrawGeometry(new SolidColorBrush(Color.FromArgb(22, a.R, a.G, a.B)), new Pen(new SolidColorBrush(a), 1), g);
        c.DrawEllipse(null, new Pen(line, 1), new Point(w * .72, h * .58), h * .33, h * .33);
    }
}
