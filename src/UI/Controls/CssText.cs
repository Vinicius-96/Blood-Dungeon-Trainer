using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Trainer.UI.Controls;

/// <summary>
/// Single-line text placed like the reference design: explicit line height, whole-pixel
/// baseline and optional letter spacing, which TextBlock does not offer.
/// </summary>
public sealed class CssText : FrameworkElement
{
    // hhea metrics of Hanken Grotesk, per em.
    private const double Ascent = 1.0;
    private const double Descent = 0.303;

    private static FrameworkPropertyMetadata Layout(object value) => new(value,
        FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits);

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(CssText),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FontFamilyProperty = System.Windows.Documents.TextElement.FontFamilyProperty.AddOwner(typeof(CssText), Layout(SystemFonts.MessageFontFamily));
    public static readonly DependencyProperty FontSizeProperty = System.Windows.Documents.TextElement.FontSizeProperty.AddOwner(typeof(CssText), Layout(15.0));
    public static readonly DependencyProperty FontWeightProperty = System.Windows.Documents.TextElement.FontWeightProperty.AddOwner(typeof(CssText), Layout(FontWeights.Normal));
    public static readonly DependencyProperty ForegroundProperty = System.Windows.Documents.TextElement.ForegroundProperty.AddOwner(typeof(CssText), Layout(Brushes.Black));
    public static readonly DependencyProperty LineHeightProperty = DependencyProperty.Register(nameof(LineHeight), typeof(double), typeof(CssText),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LetterSpacingProperty = DependencyProperty.Register(nameof(LetterSpacing), typeof(double), typeof(CssText),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    /// <summary>Line height in units; NaN uses the font's own.</summary>
    public double LineHeight { get => (double)GetValue(LineHeightProperty); set => SetValue(LineHeightProperty, value); }
    public double LetterSpacing { get => (double)GetValue(LetterSpacingProperty); set => SetValue(LetterSpacingProperty, value); }

    private double ActualLineHeight => double.IsNaN(LineHeight) ? Math.Round(FontSize * Ascent) + Math.Round(FontSize * Descent) : LineHeight;

    protected override Size MeasureOverride(Size available)
    {
        var width = Format(Text).WidthIncludingTrailingWhitespace + LetterSpacing * Text.Length;
        return new Size(Math.Max(0, Math.Min(width, available.Width)), ActualLineHeight);
    }

    protected override void OnRender(DrawingContext context)
    {
        if (Text.Length == 0) return;
        var formatted = Format(Text);
        double ascent = Math.Round(FontSize * Ascent), descent = Math.Round(FontSize * Descent);
        var baseline = Math.Floor((ActualLineHeight - ascent - descent) / 2) + ascent;
        var y = baseline - formatted.Baseline;
        if (LetterSpacing == 0)
        {
            if (formatted.WidthIncludingTrailingWhitespace > ActualWidth + 0.5)
            {
                formatted.MaxTextWidth = Math.Max(1, ActualWidth);
                formatted.MaxLineCount = 1;
                formatted.Trimming = TextTrimming.CharacterEllipsis;
            }
            context.DrawText(formatted, new Point(0, y));
            return;
        }
        for (var i = 0; i < Text.Length; i++)
        {
            // Prefix widths keep the font's kerning.
            var end = Format(Text.Substring(0, i + 1)).WidthIncludingTrailingWhitespace;
            var letter = Format(Text[i].ToString());
            context.DrawText(letter, new Point(end - letter.WidthIncludingTrailingWhitespace + i * LetterSpacing, y));
        }
    }

    private FormattedText Format(string text) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal), FontSize, Foreground,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(CssText owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(CssText);
        protected override string GetNameCore() => ((CssText)Owner).Text;
    }
}
