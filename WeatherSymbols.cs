using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BatteryWidget;

internal sealed partial class WeatherWindow
{
    private void DrawIcon(double x, double y, int? code, bool night)
    {
        if (code == null) { Label("—",x,y,16,30,TextAlignment.Center); return; }
        if (code <= 2)
        {
            double cx = x + (code == 0 ? 15 : 20);
            double cy = y + (code == 0 ? 13 : 9);
            if (night)
                Put(new Path { Data=Geometry.Parse("M11,0 A9,9 0 1 0 20,12 A10,10 0 0 1 11,0"),Fill=Brushes.LemonChiffon },cx-10,cy-9);
            else
            {
                Put(new Ellipse { Width=13,Height=13,Fill=Brushes.Gold },cx-6.5,cy-6.5);
                for(int i=0;i<8;i++)
                {
                    double dx=Math.Cos(i*Math.PI/4), dy=Math.Sin(i*Math.PI/4);
                    Put(new Line { X1=dx*9,Y1=dy*9,X2=dx*11.5,Y2=dy*11.5,
                        Stroke=Brushes.Gold,StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,
                        StrokeEndLineCap=PenLineCap.Round },cx,cy);
                }
            }
            if (code == 0) return;
        }
        Put(new Path { Fill=Brushes.White,Data=Geometry.Parse("M7,21 A5,5 0 0 1 6,11 A8,8 0 0 1 21,10 A5.6,5.6 0 1 1 23,21 Z") },x,y);
        if (code >= 95) Put(new Path { Data=Geometry.Parse("M5,0 L0,7 H4 L2,12 L11,4 H6 L9,0 Z"),Fill=Brushes.Gold },x+10,y+17);
        else if (code is >=71 and <=77 or 85 or 86) Label("• • •",x,y+15,13,30,TextAlignment.Center);
        else if (code >= 51) Put(new Path { Stroke=Foreground == Brushes.White ? Brushes.LightSkyBlue : Brushes.SteelBlue,StrokeThickness=2,Data=Geometry.Parse("M9,23 L7,27 M16,23 L14,27 M23,23 L21,27") },x,y);
        else if (code is 45 or 48) Put(new Path { Stroke=Brushes.White,Data=Geometry.Parse("M4,24 H26 M8,27 H22") },x,y);
    }

    private void SunCard(Weather.Snapshot snapshot)
    {
        var days = snapshot.Daily;
        var now = snapshot.Current.Time;
        if (days.Sunrise[0] is not DateTime rise || days.Sunset[0] is not DateTime set || rise >= set)
        {
            Label("Matahari",18,18,18,160);
            Label("Jadwal tidak tersedia",18,80,15,164);
            return;
        }
        bool day = now >= rise && now < set;
        DateTime? next = day ? set : now < rise ? rise : days.Sunrise[1];
        DateTime? following = day ? days.Sunrise[1] : now < rise ? set : days.Sunset[1];
        Label(day ? "TERBENAM" : "TERBIT",47,14,17,135);
        Put(new Path { Fill=Foreground,Data=Geometry.Parse("M4,13 A7,7 0 0 1 18,13 Z") },18,17);
        Put(new Path { Stroke=Foreground,StrokeThickness=1.5,Data=Geometry.Parse("M0,15 H22 M4,18 H18 M11,0 V4 M2,4 L5,7 M20,4 L17,7") },18,17);
        Label(next?.ToString("HH:mm") ?? "—",16,34,36,166);
        var curve = new PointCollection();
        double Y(double x) => 122-33*Math.Sin(Math.PI*(x-39)/120);
        for(int x=0;x<=198;x++) curve.Add(new Point(x,Y(x)));
        Put(new Polyline { Points=curve, Stroke=Foreground,Opacity=.38,StrokeThickness=4 },0,0);
        Put(new Rectangle { Width=198,Height=1,Fill=Foreground,Opacity=.65 },0,122);
        double pos = 39+120*((now-rise)/(set-rise));
        if (!day)
        {
            double fraction = now < rise ? (rise-now).TotalHours : (now-set).TotalHours;
            double offset = 24*Math.Min(1,fraction/Math.Max(1,(24-(set-rise).TotalHours)/2));
            pos = now < rise ? 39-offset : 159+offset;
        }
        Put(new Ellipse { Width=12,Height=12,Fill=Brushes.White,
            Effect=new System.Windows.Media.Effects.DropShadowEffect { Color=Colors.White,BlurRadius=12,ShadowDepth=0,Opacity=1 } },pos-6,Y(pos)-6);
        Label((day ? "Terbit " : "Terbenam ")+(following?.ToString("HH:mm") ?? "—"),18,157,16,164);
    }
}