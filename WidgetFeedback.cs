using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BatteryWidget;

internal static class WidgetFeedback
{
    // Animate only the content. Keep the native window, blur and resize hit areas fixed.
    internal static void Attach(Window window, UIElement content)
    {
        // Align static layout to physical pixels while leaving animated transforms continuous.
        window.UseLayoutRounding = true;
        window.SnapsToDevicePixels = true;
        // Transparent windows cannot rely on an opaque ClearType background.
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.Grayscale);
        // Keep fractional glyph advances, especially at fractional Windows scaling.
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
        TextOptions.SetTextHintingMode(window, TextHintingMode.Fixed);

        var scale = new ScaleTransform();
        content.RenderTransformOrigin = new Point(.5,.5);
        content.RenderTransform = scale;

        void Resize(double target, int duration, double? start = null)
        {
            double from = start ?? scale.ScaleX;
            scale.ScaleX = scale.ScaleY = target;
            var transition = Animation(from,target,duration);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,transition);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,transition);
        }

        window.IsVisibleChanged += (_,e) =>
        {
            if (e.NewValue is true) Resize(1,220,.983);
            else Resize(1,0);
        };
        window.GotMouseCapture += (_,e) =>
        {
            if (e.OriginalSource == window)
                Resize(.989,95);
        };
        window.LostMouseCapture += (_,e) =>
        {
            if (e.OriginalSource == window) Resize(1,165);
        };
    }

    private static DoubleAnimation? Animation(double from,double to,int duration) =>
        SystemParameters.ClientAreaAnimation && duration > 0 && Math.Abs(from-to) > .0001
            ? DeviceTile.Ease(from,to,duration) : null;

    internal static void Fade(UIElement element,double target,int duration)
    {
        double from = element.Opacity;
        element.Opacity = target;
        element.BeginAnimation(UIElement.OpacityProperty,Animation(from,target,duration));
    }

    internal static void Reveal(UIElement content, double horizontal = 0)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        content.BeginAnimation(UIElement.OpacityProperty,DeviceTile.Ease(.78,1,165));
        if (horizontal == 0) return;
        var slide = new TranslateTransform();
        content.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.XProperty,DeviceTile.Ease(horizontal,0,190));
    }
}
