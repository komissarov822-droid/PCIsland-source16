using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

// Бегущая строка: короткий текст стоит, длинный плавно едет по кругу с пробелом
class Marquee : Canvas
{
    readonly TextBlock label = new() { Foreground = Brushes.White };
    readonly TranslateTransform shift = new();
    string key;

    public Marquee(double fontSize)
    {
        label.FontSize = fontSize; label.RenderTransform = shift;
        Height = fontSize * 1.5; ClipToBounds = true; Children.Add(label);
    }

    public void Set(string text, double width)
    {
        if (key == width + text) return;
        key = width + text; Width = width;
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        double Measure(string s) { label.Text = s; label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return label.DesiredSize.Width; }
        if (Measure(text) <= width) return;
        const string gap = "          ";
        double step = Measure(text + gap + "|") - Measure("|");
        label.Text = text + gap + text;
        var pause = TimeSpan.FromSeconds(1.5);
        var move = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        move.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(pause)));
        move.KeyFrames.Add(new LinearDoubleKeyFrame(-step, KeyTime.FromTimeSpan(pause + TimeSpan.FromSeconds(step / 35))));
        shift.BeginAnimation(TranslateTransform.XProperty, move);
    }
}
