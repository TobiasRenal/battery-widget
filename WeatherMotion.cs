using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;


namespace BatteryWidget;

internal sealed partial class WeatherWindow
{
    private readonly Canvas atmosphere = new() { IsHitTestVisible = false };
    private readonly TranslateTransform drift = new();

    private void StopSky()
    {
        drift.BeginAnimation(TranslateTransform.XProperty,null);
        drift.BeginAnimation(TranslateTransform.YProperty,null);
        atmosphere.Children.Clear();
    }

    private bool paused;
    internal void PauseSky(bool value)
    {
        paused = value;
        if (value) StopSky();
        else if (IsVisible) AnimateSky();
    }

    private void AnimateSky()
    {
        StopSky();
        if (paused || !SystemParameters.ClientAreaAnimation || stale || data?.Current.Weather_code is not int code || code < 1) return;
        double width = Width-2, height = Height-2;
        atmosphere.Clip = new RectangleGeometry(new Rect(0,0,width,height),23,23);
        bool snow = code is 71 or 73 or 75 or 77 or 85 or 86;
        bool wet = code >= 51;
        var art = new DrawingGroup();
        var random = new Random(103);
        using (var dc = art.Open())
        {
            if (wet)
            {
                var pen = new Pen(Brushes.White,1.25);
                // Repeat the same diagonal strip so the loop has no visible reset.
                for (int i=0; i<width/(snow ? 15 : 10);i++)
                {
                    double x = random.NextDouble()*(width+128);
                    double y = random.NextDouble()*100;
                    double length = 5+random.NextDouble()*10;
                    for (int band=-1;band<=height/100;band++)
                    {
                        var p = new Point(x-16*band,y+100*band);
                        if (snow) dc.DrawEllipse(Brushes.White,null,p,1.7,1.7);
                        else dc.DrawLine(pen,p,p+new Vector(-length*.16,length));
                    }
                }
            }
            else
            {
                var cloud = new RadialGradientBrush(Colors.White,Color.FromArgb(0,255,255,255));
                for(int i=0;i<6;i++)
                    dc.DrawEllipse(cloud,null,new Point(random.NextDouble()*width,random.NextDouble()*height),
                        65+random.Next(75),code is 45 or 48 ? 18 : 42);
            }
        }
        art.Freeze();
        var scene = new DrawingVisualHost(art) { RenderTransform=drift,Opacity=wet ? .30 : .18 };
        atmosphere.Children.Add(scene);
        void Move(DependencyProperty axis,double start,double end)
        {
            var motion = new DoubleAnimation(start,end,TimeSpan.FromSeconds(!wet ? 12 : snow ? 5 : 2.2))
            {
                RepeatBehavior = RepeatBehavior.Forever, AutoReverse = !wet,
                EasingFunction = wet ? null : new SineEase { EasingMode=EasingMode.EaseInOut }
            };
            drift.BeginAnimation(axis,motion);
        }
        Move(TranslateTransform.XProperty,wet ? 0 : -32,wet ? -16 : 32);
        if (wet) Move(TranslateTransform.YProperty,0,100);
    }

    private sealed class DrawingVisualHost(Drawing drawing) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => dc.DrawDrawing(drawing);
    }
}