using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Trainer.UI.Controls;

public enum GlassStyle { Connection, ActiveMods, LeftPanel, RightPanel }

/// <summary>
/// Frosted card. The fog and the shadow are blurred numerically once per size and kept as
/// bitmaps, so nothing is recomputed while the trainer is idle and text is never blurred.
/// </summary>
public sealed class GlassCard : Decorator
{
    private const double Radius = 8;
    private const double ShadowOffset = 6, ShadowSigma = 10, ShadowOpacity = 0.35;
    private const int ShadowMargin = 30;
    private const string Strong = "Brush.GlassFogStrong", Soft = "Brush.GlassFogSoft";

    /// <summary>One blurred ellipse; edges are offsets from the card's inner border, as in the design.</summary>
    private sealed record Fog(string Brush, double Width, double Height, double? Left, double? Top, double? Right, double? Bottom);

    private static readonly Dictionary<GlassStyle, (double Sigma, Fog[] Fogs)> Styles = new()
    {
        [GlassStyle.Connection] = (28, [new(Strong, 190, 110, -50, -40, null, null), new(Soft, 190, 100, null, null, -30, -50)]),
        [GlassStyle.ActiveMods] = (28, [new(Soft, 190, 100, 20, null, null, -50), new(Strong, 180, 110, null, -40, -40, null)]),
        [GlassStyle.LeftPanel] = (48, [new(Strong, 260, 200, null, -50, -70, null), new(Soft, 280, 220, -80, null, null, -40)]),
        [GlassStyle.RightPanel] = (48, [new(Strong, 260, 200, -70, null, null, -40), new(Soft, 280, 220, null, -40, -80, null)]),
    };

    public static readonly DependencyProperty GlassProperty = DependencyProperty.Register(nameof(Glass), typeof(GlassStyle), typeof(GlassCard),
        new FrameworkPropertyMetadata(GlassStyle.Connection, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(nameof(Padding), typeof(Thickness), typeof(GlassCard),
        new FrameworkPropertyMetadata(new Thickness(), FrameworkPropertyMetadataOptions.AffectsMeasure));

    public GlassStyle Glass { get => (GlassStyle)GetValue(GlassProperty); set => SetValue(GlassProperty, value); }
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }

    /// <summary>The fog is so soft that one sample every few units is enough; the rest is interpolated.</summary>
    private const int FogStep = 4;

    private static readonly Dictionary<(GlassStyle, Size), (ImageSource Fog, ImageSource Shadow)> Cache = [];

    private Size Inset => new(Padding.Left + Padding.Right + 2, Padding.Top + Padding.Bottom + 2);

    protected override Size MeasureOverride(Size available)
    {
        Child?.Measure(new Size(Math.Max(0, available.Width - Inset.Width), Math.Max(0, available.Height - Inset.Height)));
        var child = Child?.DesiredSize ?? default;
        return new Size(child.Width + Inset.Width, child.Height + Inset.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        Child?.Arrange(new Rect(Padding.Left + 1, Padding.Top + 1,
            Math.Max(0, size.Width - Inset.Width), Math.Max(0, size.Height - Inset.Height)));
        return size;
    }

    protected override void OnRender(DrawingContext context)
    {
        if (ActualWidth < 4 || ActualHeight < 4) return;
        if (!Cache.TryGetValue((Glass, RenderSize), out var layers))
        {
            layers = (RenderFog(ActualWidth - 2, ActualHeight - 2, Styles[Glass].Sigma, Styles[Glass].Fogs), RenderShadow(ActualWidth, ActualHeight, (Color)FindResource("Color.Shadow")));
            Cache[(Glass, RenderSize)] = layers;
        }
        var bounds = new Rect(RenderSize);
        var margin = Rect.Inflate(bounds, ShadowMargin, ShadowMargin);
        margin.Offset(0, ShadowOffset);
        context.DrawImage(layers.Shadow, margin);
        context.DrawRoundedRectangle((Brush)FindResource("Brush.Card"), null, bounds, Radius, Radius);
        context.DrawRoundedRectangle(new ImageBrush(layers.Fog) { Stretch = Stretch.Fill }, null, Rect.Inflate(bounds, -1, -1), Radius - 1, Radius - 1);
        context.DrawRoundedRectangle(null, new Pen((Brush)FindResource("Brush.CardBorder"), 1), Rect.Inflate(bounds, -0.5, -0.5), Radius - 0.5, Radius - 0.5);
    }

    private Color Token(string brush) => ((SolidColorBrush)FindResource(brush)).Color;

    private BitmapSource RenderFog(double width, double height, double sigma, Fog[] fogs)
    {
        int w = (int)Math.Ceiling(width), h = (int)Math.Ceiling(height);
        var card = Token("Brush.Card");
        double[] back = [card.B, card.G, card.R];
        var pixels = new double[w * h * 3];
        for (var i = 0; i < pixels.Length; i++) pixels[i] = back[i % 3];
        foreach (var fog in fogs)
        {
            var color = Token(fog.Brush);
            var left = fog.Left ?? width - fog.Right!.Value - fog.Width;
            var top = fog.Top ?? height - fog.Bottom!.Value - fog.Height;
            double cx = left + fog.Width / 2, cy = top + fog.Height / 2, rx = fog.Width / 2, ry = fog.Height / 2;
            int gridWidth = w / FogStep + 3, gridHeight = h / FogStep + 3;
            var grid = Blur(gridWidth, gridHeight, sigma / FogStep, (x, y) =>
                Coverage((x - 1) * FogStep - cx, (y - 1) * FogStep - cy, rx, ry));
            for (var i = 0; i < w * h; i++)
            {
                double gx = (i % w + 0.5) / FogStep + 0.5, gy = (i / w + 0.5) / FogStep + 0.5;
                int x0 = (int)gx, y0 = (int)gy;
                double fx = gx - x0, fy = gy - y0;
                var at = y0 * gridWidth + x0;
                var alpha = (grid[at] * (1 - fx) + grid[at + 1] * fx) * (1 - fy)
                    + (grid[at + gridWidth] * (1 - fx) + grid[at + gridWidth + 1] * fx) * fy;
                pixels[i * 3] += (color.B - pixels[i * 3]) * alpha;
                pixels[i * 3 + 1] += (color.G - pixels[i * 3 + 1]) * alpha;
                pixels[i * 3 + 2] += (color.R - pixels[i * 3 + 2]) * alpha;
            }
        }
        // Veil in the card colour at 50%.
        return Freeze(w, h, PixelFormats.Bgr24, [.. pixels.Select((p, i) => (byte)Math.Round((p + back[i % 3]) / 2))], w * 3);
    }

    /// <summary>How much of a grid cell the ellipse covers.</summary>
    private static double Coverage(double x, double y, double rx, double ry)
    {
        var hits = 0;
        for (var i = 0; i < 16; i++)
        {
            double px = x + (i % 4 - 1.5) * FogStep / 4, py = y + (i / 4 - 1.5) * FogStep / 4;
            if (px * px / (rx * rx) + py * py / (ry * ry) <= 1) hits++;
        }
        return hits / 16.0;
    }

    private static BitmapSource RenderShadow(double width, double height, Color color)
    {
        int w = (int)Math.Round(width) + 2 * ShadowMargin, h = (int)Math.Round(height) + 2 * ShadowMargin;
        var alpha = Blur(w, h, ShadowSigma, (x, y) =>
        {
            double dx = Math.Max(0, Math.Abs(x - w / 2.0) - width / 2 + Radius), dy = Math.Max(0, Math.Abs(y - h / 2.0) - height / 2 + Radius);
            return dx * dx + dy * dy <= Radius * Radius ? 1 : 0;
        });
        var bytes = new byte[w * h * 4];
        for (var i = 0; i < alpha.Length; i++)
        {
            (bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2]) = (color.B, color.G, color.R);
            bytes[i * 4 + 3] = (byte)Math.Round(255 * ShadowOpacity * alpha[i]);
        }
        return Freeze(w, h, PixelFormats.Bgra32, bytes, w * 4);
    }

    /// <summary>Gaussian blur of a shape, sampled over an area large enough to include what lies outside the result.</summary>
    private static double[] Blur(int width, int height, double sigma, Func<double, double, double> shape)
    {
        var reach = (int)Math.Ceiling(sigma * 3);
        var kernel = Enumerable.Range(-reach, 2 * reach + 1).Select(i => Math.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        var total = kernel.Sum();
        int paddedHeight = height + 2 * reach, paddedWidth = width + 2 * reach;
        var rows = new double[width * paddedHeight];
        Parallel.For(0, paddedHeight, y =>
        {
            var prefix = new double[paddedWidth];
            for (var x = 0; x < paddedWidth; x++) prefix[x] = shape(x - reach + 0.5, y - reach + 0.5);
            for (var x = 0; x < width; x++)
            {
                double sum = 0;
                for (var k = 0; k < kernel.Length; k++) sum += kernel[k] * prefix[x + k];
                rows[y * width + x] = sum / total;
            }
        });
        var result = new double[width * height];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                double sum = 0;
                for (var k = 0; k < kernel.Length; k++) sum += kernel[k] * rows[(y + k) * width + x];
                result[y * width + x] = sum / total;
            }
        });
        return result;
    }

    private static BitmapSource Freeze(int w, int h, PixelFormat format, byte[] pixels, int stride)
    {
        var image = BitmapSource.Create(w, h, 96, 96, format, null, pixels, stride);
        image.Freeze();
        return image;
    }
}
