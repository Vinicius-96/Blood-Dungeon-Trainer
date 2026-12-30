using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Trainer.UI.Controls;

/// <summary>Square card with the centre of a picture and rounded corners.</summary>
public sealed class CoverCard : FrameworkElement
{
    private const double Radius = 10;

    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(nameof(Source), typeof(BitmapSource), typeof(CoverCard),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public BitmapSource? Source { get => (BitmapSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    protected override void OnRender(DrawingContext context)
    {
        if (Source is null || ActualWidth < 1) return;
        var bounds = new Rect(RenderSize);
        var brush = new ImageBrush(Source) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        context.DrawRoundedRectangle(brush, null, bounds, Radius, Radius);
        context.DrawRoundedRectangle(null, new Pen((Brush)FindResource("Brush.CardBorder"), 1), Rect.Inflate(bounds, -0.5, -0.5), Radius - 0.5, Radius - 0.5);
    }
}
