using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace BatteryWidget;

internal sealed class ClockWindow : Window
{
    internal MainWindow.WidgetMotion Motion { get; }
    private readonly DispatcherTimer timer = new();
    private readonly ClockFace face = new();
    private WeatherCity?[] cities = [];
    private ClockLayout layout;

    internal ClockWindow(MainWindow host)
    {
        Title = "Glance · Jam";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowActivated = ShowInTaskbar = false;
        Background = Brushes.Transparent;
        Content = face;
        WidgetFeedback.Attach(this, face);
        Motion = new MainWindow.WidgetMotion(host, this);
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            MainWindow.MakePassive(hwnd);
            HwndSource.FromHwnd(hwnd)?.AddHook(Messages);
        };
        Loaded += (_, _) => { Motion.Fit(); Tick(); };
        face.IsVisibleChanged += (_, _) => Tick();
        Closed += (_, _) => { timer.Stop(); face.StopHands(); };
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => { Motion.Fit(); face.Reset(); });
        MouseRightButtonUp += (_, _) => host.WidgetMenu(this);
        MouseEnter += (_, _) => WidgetFeedback.Fade(face,1,140);
        MouseLeave += (_, _) => WidgetFeedback.Fade(face,.94,190);
        timer.Tick += (_, _) => Tick();
    }

    private IntPtr Messages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x21) { handled = true; return new IntPtr(3); }
        if (msg == 0x7E || (msg == 0x1A && (int)w == 47)) Dispatcher.InvokeAsync(Motion.Fit);
        if (msg == 0x1E || (msg == 0x218 && (int)w is 7 or 18))
            Dispatcher.InvokeAsync(() =>
            {
                if (!IsVisible) return;
                TimeZoneInfo.ClearCachedData();
                Configure(layout,cities);
            });
        return IntPtr.Zero;
    }

    internal void SetFormat(bool twelve, bool seconds)
    {
        face.TwelveHour = twelve;
        face.ShowSeconds = seconds;
    }

    internal void Configure(ClockLayout style, WeatherCity?[] selection)
    {
        bool changed = layout != style;
        layout = style;
        cities = selection;
        Motion.Stop();
        Width = style == ClockLayout.WorldRow ? WidgetSettings.DoubleWidth : WidgetSettings.RowHeight;
        Height = WidgetSettings.RowHeight;
        face.Configure(style, selection);
        if (!IsVisible) return;
        UpdateLayout();
        Motion.Fit();
        Tick();
        if (changed) WidgetFeedback.Reveal((UIElement)Content);
    }

    private bool paused;
    internal void PauseClock(bool value)
    {
        paused = value;
        Tick();
    }

    private void Tick()
    {
        timer.Stop();
        if (paused || !IsVisible || !face.IsVisible) { face.StopHands(); return; }
        var now = DateTimeOffset.UtcNow;
        face.Update(now);
        const int period = 60000;
        timer.Interval = TimeSpan.FromMilliseconds(period - now.ToUnixTimeMilliseconds() % period + 5);
        timer.Start();
    }
}

internal sealed class ClockFace : FrameworkElement
{
    private static readonly Brush Panel = SolidColorBrushFor(30,30,33);
    private static readonly Brush Slate = SolidColorBrushFor(56,56,59);
    private static readonly Brush Muted = SolidColorBrushFor(158,158,164);
    private static readonly Brush Orange = SolidColorBrushFor(255,159,10);
    private static readonly Brush Ink = SolidColorBrushFor(24,24,27);
    private static readonly Pen Second = new(Orange,1.4);
    private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");
    private readonly FontFamily text = (FontFamily)Application.Current.FindResource("WidgetText");
    private readonly FontFamily display = (FontFamily)Application.Current.FindResource("WidgetDisplay");
    private readonly DrawingGroup dial = new();
    private ClockLayout style;
    private (string Name, TimeZoneInfo Zone)[] zones = [];
    private readonly DateTimeOffset[] times = new DateTimeOffset[4];
    internal bool TwelveHour { get; set; }
    internal bool ShowSeconds { get; set; } = true;
    private long minute = -1;
    private readonly System.Collections.Generic.List<RotateTransform> hands = new(12);

    internal void StopHands()
    {
        foreach (var hand in hands) hand.BeginAnimation(RotateTransform.AngleProperty, null);
        hands.Clear();
    }

    private void AddHand(Point center, double seconds, int revolution)
    {
        double angle = 360 * (seconds % revolution) / revolution;
        var rotation = new RotateTransform(angle, center.X, center.Y);
        // Keep moving through the minute boundary even if the UI timer runs late.
        var turn = new DoubleAnimation(angle,angle+360,TimeSpan.FromSeconds(revolution))
            { RepeatBehavior = RepeatBehavior.Forever };
        rotation.BeginAnimation(RotateTransform.AngleProperty,turn);
        hands.Add(rotation);
    }
    private bool World => zones.Length == 4;

    private static SolidColorBrush SolidColorBrushFor(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r,g,b));
        brush.Freeze();
        return brush;
    }

    internal void Configure(ClockLayout layout, WeatherCity?[] cities)
    {
        style = layout;
        zones = cities.Select(city =>
        {
            if (city?.Timezone != null && TimeZoneInfo.TryFindSystemTimeZoneById(city.Timezone,out var zone))
                return (city.Name,zone);
            return ("Lokal",TimeZoneInfo.Local);
        }).ToArray();
        Reset();
    }

    internal void Reset() { minute = -1; Update(DateTimeOffset.UtcNow); }

    internal void Update(DateTimeOffset now)
    {
        for (int i=0;i<zones.Length;i++) times[i] = TimeZoneInfo.ConvertTime(now,zones[i].Zone);
        long current = now.ToUnixTimeSeconds()/60;
        if (minute != current)
        {
            minute = current;
            using var dc = dial.Open();
            bool digital = style == ClockLayout.Digital;
            dc.DrawRoundedRectangle(digital ? Brushes.White : Panel,null,
                new Rect(0,0,style == ClockLayout.WorldRow ? WidgetSettings.DoubleWidth : WidgetSettings.RowHeight,WidgetSettings.RowHeight),24,24);
            for (int i=0;i<zones.Length;i++)
            {
                if (digital) Digital(dc,times[i],Code(zones[i].Name));
                else Analog(dc,i,now.ToLocalTime());
            }
            ToolTip = string.Join("\n",zones.Select((z,i) => $"{z.Name} · {times[i].ToString("ddd, dd MMM",Id)} {TimeLabel(times[i])}"));
        }
        StopHands();
        if (style != ClockLayout.Digital && IsVisible)
        {
            // Re-sync to wall time once a minute. WPF animates just the hands between ticks.
            for (int i = 0; i < zones.Length; i++)
            {
                double seconds = times[i].TimeOfDay.TotalSeconds;
                var center = Center(i);
                AddHand(center, seconds, 43200);
                AddHand(center, seconds, 3600);
                if (ShowSeconds) AddHand(center, seconds, 60);
            }
        }
        InvalidateVisual();
    }

    private static string Code(string name) => name switch
    {
        "Lokal" => "LOKAL", "São Paulo" => "SAO", "New York" => "NYC", "Jakarta" => "JKT",
        "Bandung" => "BDG", "Shenzhen" => "SZX", "London" => "LON", "Sydney" => "SYD",
        "Tokyo" => "TOK", "Mumbai" => "BOM", "Dakar" => "DKR",
        _ => StringInfo.ParseCombiningCharacters(name).Length > 3
            ? new StringInfo(name).SubstringByTextElements(0,3).ToUpperInvariant() : name.ToUpperInvariant()
    };

    private void Label(DrawingContext dc,string value,Point center,double size,Brush color,double width, bool bold=false)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var line = new FormattedText(value,Id,FlowDirection.LeftToRight,
            new Typeface(size >= 20 ? display : text,FontStyles.Normal,bold ? FontWeights.Bold : FontWeights.SemiBold,FontStretches.Normal),
            size,color,null,TextFormattingMode.Ideal,dpi.PixelsPerDip);
        // Re-measure at the fitted size instead of squeezing glyphs horizontally.
        if (line.Width > width)
            line.SetFontSize(size * width / line.Width);
        double x = Math.Round((center.X-line.Width/2)*dpi.DpiScaleX)/dpi.DpiScaleX;
        double y = Math.Round((center.Y-line.Height/2)*dpi.DpiScaleY)/dpi.DpiScaleY;
        dc.DrawText(line,new Point(x,y));
    }

    private Point Center(int i) => style switch
    {
        ClockLayout.WorldRow => new(57.5+99*i,73),
        ClockLayout.WorldGrid => new(56+88*(i%2),56+88*(i/2)),
        _ => new(100,100)
    };

    private static Vector Direction(double fraction)
    {
        double angle = fraction*Math.Tau;
        return new Vector(Math.Sin(angle),-Math.Cos(angle));
    }

    private bool Light(int i) => style == ClockLayout.Classic || (World && times[i].Hour is >= 6 and < 18);
    private static Pen Stroke(Brush color,double width) => new(color,width)
        { StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round };

    private void Analog(DrawingContext dc,int i,DateTimeOffset local)
    {
        Point c = Center(i);
        double radius = World ? 39 : 94;
        Brush ink = Light(i) ? Ink : Brushes.White;
        bool minimal = style == ClockLayout.Minimal;
        dc.DrawEllipse(Light(i) ? Brushes.White : Slate,null,c,radius,radius);
        if (!World)
        {
            for(int k=0;k<60;k++)
            {
                if (minimal && k%5!=0) continue;
                var d = Direction(k/60d);
                dc.DrawLine(Stroke(minimal ? Brushes.LightGray : k%5==0 ? Ink : Muted,minimal ? 5 : 1.8),
                    c+d*(minimal ? 66 : 84),c+d*89);
            }
        }
        if (!minimal)
            for(int k=1;k<=12;k++)
                Label(dc,k.ToString(),c+Direction(k/12d)*(World ? 31 : 70),World ? 9.5 : 19,ink,World ? 13 : 28,true);
        if (style != ClockLayout.WorldRow)
        {
            Label(dc,Code(zones[i].Name),c+new Vector(0,World ? -15 : -34),World ? 8 : 16,Muted,World ? 30 : 58,true);
            if (!World) Label(dc,times[i].Day.ToString(),c+new Vector(0,32),16,Muted,48);
            return;
        }
        var difference = times[i].Offset-local.Offset;
        int day = (times[i].Date-local.Date).Days;
        string delta = difference == TimeSpan.Zero ? "0 jam" :
            (difference < TimeSpan.Zero ? "−" : "+") + (int)Math.Abs(difference.TotalHours)
            + (difference.Minutes == 0 ? " jam" : $":{Math.Abs(difference.Minutes):00}");
        Label(dc,zones[i].Name,new(c.X,127),14,Brushes.White,93,true);
        Label(dc,day switch { -1 => "Kemarin", 0 => "Hari ini", 1 => "Besok", _ => times[i].ToString("dd MMM",Id) },
            new(c.X,144),13,Muted,92);
        Label(dc,delta,new(c.X,161),13,Muted,92);
    }

    private string TimeLabel(DateTimeOffset time) =>
        time.ToString(TwelveHour ? "h:mm tt" : "HH:mm", CultureInfo.InvariantCulture);

    private void Digital(DrawingContext dc, DateTimeOffset time, string code)
    {
        for(int n=0;n<4;n++)
        {
            dc.PushTransform(new RotateTransform(90*n,100,100));
            for(int j=0;j<15;j++)
            {
                double x = 21+j*10.6;
                double offset = (x-100)/85;
                dc.DrawLine(Stroke((n*15+j)<time.Minute ? Ink : Brushes.Silver,2.4),
                    new Point(x,9+offset*offset*3),new Point(x-offset*4,16+offset*offset*3));
            }
            dc.Pop();
        }
        Label(dc,code,new(100,44),16,Muted,100,true);
        Label(dc,time.ToString(TwelveHour ? "h:mm" : "HH:mm",CultureInfo.InvariantCulture),
            new(100,TwelveHour ? 101 : 111),TwelveHour ? 74 : 86,Ink,151,true);
        if (TwelveHour) Label(dc,time.ToString("tt",CultureInfo.InvariantCulture),new(100,157),15,Muted,64,true);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawDrawing(dial);
        if (hands.Count == 0) return;
        for(int i=0;i<zones.Length;i++)
        {
            var c = Center(i);
            Brush ink = Light(i) ? Ink : Brushes.White;
            double scale = World ? .43 : 1;
            var pen = Stroke(ink,6*scale);
            int first = i * (ShowSeconds ? 3 : 2);
            dc.PushTransform(hands[first]);
            dc.DrawLine(pen,c,new Point(c.X,c.Y-47*scale));
            dc.Pop();
            dc.PushTransform(hands[first+1]);
            dc.DrawLine(pen,c,new Point(c.X,c.Y-77*scale));
            dc.Pop();
            dc.DrawEllipse(ink,null,c,5*scale,5*scale);
            if (!ShowSeconds) continue;
            dc.PushTransform(hands[first+2]);
            dc.DrawLine(Second,new Point(c.X,c.Y+12*scale),new Point(c.X,c.Y-88*scale));
            dc.Pop();
            dc.DrawEllipse(Orange,null,c,3*scale,3*scale);
            dc.DrawEllipse(ink,null,c,1.5*scale,1.5*scale);
        }
    }
}
