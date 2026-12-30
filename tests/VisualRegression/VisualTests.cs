using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Trainer.Core.GameDetection;
using Trainer.Core.Hotkeys;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Games.BloodDungeon.Features;
using Trainer.UI.Controls;
using Trainer.UI.Services;
using Trainer.UI.ViewModels;
using Trainer.UI.Views;

namespace Trainer.Tests;

/// <summary>Stands in for the core so every state can be drawn. Exists only in this test project.</summary>
public sealed class SampleController(IReadOnlyList<Feature> features) : ITrainerController
{
    private readonly Dictionary<string, FeatureManager> _none = [];
    public ConnectionState State { get; set; } = ConnectionState.Connected;
    public GuardResult Readiness { get; set; } = GuardResult.Ready;
    public IReadOnlyList<Feature> Features => features;
    public int ActiveCount { get; set; }
    public DetectedGame? Game { get; set; }
    public event Action? Changed;
    public void Toggle(string id) => Changed?.Invoke();
    public void SetValue(string id, double value) => _ = _none;
    public void ResetAll() { }
    public void Disconnect() { }
    public void Reconnect() { }
}

public sealed class WpfFixture : IDisposable
{
    private readonly Thread _thread;
    private Dispatcher _dispatcher = null!;
    public LocalizationService Localization { get; private set; } = null!;

    public WpfFixture()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Trainer;component/UI/Themes/LightGlass/LightGlass.xaml") });
            Localization = new LocalizationService(app.Resources);
            _dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    public T Run<T>(Func<T> action) => _dispatcher.Invoke(action);
    public void Pump() => _dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    public void Dispose() { _dispatcher.InvokeShutdown(); _thread.Join(3000); }
}

public class VisualTests(WpfFixture wpf) : IClassFixture<WpfFixture>
{
    private static string Root([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", ".."));
    private static string Output => Directory.CreateDirectory(Path.Combine(Root(), "artifacts", "visual")).FullName;

    /// <summary>Same mods, names and states as the reference drawing.</summary>
    private static (SampleController, Dictionary<string, string>) Reference(bool on)
    {
        double[] a = [1, 2, 5, 10], b = [1, 1.5, 2, 3];
        (string Name, bool On, double[]? Values, double Value)[] rows =
        [
            ("Infinite Health", true, null, 1), ("God Mode", false, null, 1), ("Infinite Stamina", false, null, 1),
            ("Damage Multiplier", true, a, 5), ("Attack Speed", false, b, 1), ("No Cooldown", true, null, 1),
            ("Infinite Money", true, null, 1), ("Infinite Resources", false, null, 1), ("EXP Multiplier", false, a, 1),
            ("Infinite Items", false, null, 1), ("Free Upgrades", false, null, 1), ("Game Speed", false, b, 1),
        ];
        var names = new Dictionary<string, string>();
        var features = rows.Select((row, i) =>
        {
            var id = "Ref" + i;
            names["Feature." + id] = row.Name;
            var category = i < 6 ? BloodDungeonFeatures.PlayerCombat : BloodDungeonFeatures.ItemsProgression;
            var key = i < 6 ? HotkeyGesture.Num(i + 1) : HotkeyGesture.Ctrl(i - 5);
            var metadata = row.Values is null ? FeatureMetadata.Toggle(id, category, key) : FeatureMetadata.Multiplier(id, category, key, row.Values);
            return (Feature)new SampleFeature(metadata, on && row.On, on ? row.Value : 1);
        }).ToList();
        return (new SampleController(features) { ActiveCount = on ? 4 : 0 }, names);
    }

    private BitmapSource Capture(SampleController controller, string file, string language = LocalizationService.English, double scale = 1, Dictionary<string, string>? names = null, double height = 2000, int settle = 220)
    {
        TrainerWindow? window = null;
        wpf.Run(() =>
        {
            wpf.Localization.SetLanguage(language);
            window = new TrainerWindow(new MainViewModel("Blood Dungeon", "1.0.0", controller, wpf.Localization), height) { Left = -5000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
            foreach (var (key, value) in names ?? []) window.Resources[key] = value;
            window.Show();
            return 0;
        });
        wpf.Pump();
        Thread.Sleep(settle); // switch animation
        wpf.Pump();
        return wpf.Run(() =>
        {
            var visual = (FrameworkElement)window!.Content;
            var image = new RenderTargetBitmap((int)(visual.ActualWidth * scale), (int)(visual.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var context = backdrop.RenderOpen()) context.DrawRectangle(Brushes.White, null, new Rect(visual.RenderSize));
            image.Render(backdrop);
            image.Render(visual);
            window.Close();
            Save(image, file);
            var result = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
            result.Freeze();
            return (BitmapSource)result;
        });
    }

    private static void Save(BitmapSource image, string file)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(Output, file));
        encoder.Save(stream);
    }

    private static byte[] Pixels(BitmapSource image)
    {
        var data = new byte[image.PixelWidth * image.PixelHeight * 3];
        image.CopyPixels(data, image.PixelWidth * 3, 0);
        return data;
    }

    [Fact]
    public void The_language_menu_is_in_capitals_like_its_button()
    {
        var (texts, button, chosen) = wpf.Run(() =>
        {
            var window = Open(cover: null, ConnectionState.Connected);
            var menu = ((System.Windows.Controls.Primitives.Popup)window.FindName("LanguageMenu")).Child; // measured without opening it on the screen
            menu.Measure(new Size(500, 500));
            menu.Arrange(new Rect(menu.DesiredSize));
            menu.UpdateLayout();
            var items = Descendants(menu).OfType<System.Windows.Controls.Button>().ToList();
            var shown = items.Select(b => Descendants(b).OfType<System.Windows.Controls.TextBlock>().Single().Text).ToList();
            var languages = items.Select(b => { b.Command.Execute(b.CommandParameter); return (wpf.Localization.Language, ((MainViewModel)window.DataContext).LanguageLabel); }).ToList();
            window.Close();
            return (shown, languages.Select(l => l.LanguageLabel).ToList(), languages.Select(l => l.Language).ToList());
        });
        Assert.Equal(["EN-US", "PT-BR"], texts);
        Assert.Equal(texts, button);
        Assert.Equal(LocalizationService.Languages, chosen);
    }

    [Theory]
    [InlineData(ConnectionState.Connected, 0, false)]
    [InlineData(ConnectionState.Connected, 1, true)]
    [InlineData(ConnectionState.Disconnected, 0, false)]
    public void Reset_is_available_only_with_a_mod_on(ConnectionState state, int active, bool expected)
    {
        var (controller, _) = Reference(active > 0);
        (controller.State, controller.ActiveCount) = (state, active);
        Assert.Equal(expected, wpf.Run(() => new MainViewModel("Blood Dungeon", "1.0.0", controller, wpf.Localization).CanReset));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    [InlineData(false, 2)]
    public void Matches_the_reference(bool on, int scale)
    {
        var suffix = $"{(on ? "on" : "off")}@{scale}x";
        int width = 768 * scale, height = 740 * scale;
        var (controller, names) = Reference(on);
        // The reference has no moving light: the one on the status passes until 1.2 s, the one on the logo from 1.2 s to 3 s, and both rest until 4 s.
        var actual = Pixels(Capture(controller, $"actual-{suffix}.png", scale: scale, names: names, settle: 3300));
        var image = new FormatConvertedBitmap(BitmapFrame.Create(new Uri(Path.Combine(Root(), "assets", "References", $"C1-reference-{suffix}.png"))), PixelFormats.Bgr24, null, 0);
        var expected = Pixels(image);
        Assert.Equal((width, height), (image.PixelWidth, image.PixelHeight));

        var difference = new byte[actual.Length];
        long total = 0;
        int above8 = 0, above64 = 0;
        for (var i = 0; i < actual.Length; i += 3)
        {
            var worst = 0;
            for (var c = 0; c < 3; c++)
            {
                var d = Math.Abs(actual[i + c] - expected[i + c]);
                total += d;
                worst = Math.Max(worst, d);
                difference[i + c] = (byte)(255 - Math.Min(255, d * 4));
            }
            if (worst > 8) above8++;
            if (worst > 64) above64++;
        }
        double count = width * height;
        var report = FormattableString.Invariant($"mean={total / (count * 3):F3} above8={above8 / count:P2} above64={above64 / count:P2}");
        File.WriteAllText(Path.Combine(Output, $"report-{suffix}.txt"), report);
        Save(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, difference, width * 3), $"difference-{suffix}.png");
        // Regression limits just above what was measured; text smoothing differs between Edge and WPF,
        // and Edge draws light text on a dark background thicker (the names, the title and the store badge; shapes match as before).
        // Rounded to the precision in which the limits were noted.
        Assert.True(Math.Round(total / (count * 3), 1) <= (scale == 1 ? 1.7 : 2.4) && above64 / count < (scale == 1 ? 0.007 : 0.013), report);
    }

    [Fact]
    public void Font_is_loaded_from_the_trainer_in_all_weights()
    {
        var missing = wpf.Run(() =>
        {
            var family = (FontFamily)Application.Current.FindResource("Font.UI");
            var problems = new List<string>();
            foreach (var weight in (FontWeight[])[FontWeights.Normal, FontWeights.Medium, FontWeights.SemiBold, FontWeights.Bold])
            {
                if (!new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal).TryGetGlyphTypeface(out var glyphs)
                    || !glyphs.FamilyNames.Values.Any(n => n.StartsWith("Hanken Grotesk"))
                    || glyphs.Weight != weight || glyphs.StyleSimulations != StyleSimulations.None)
                    problems.Add($"{weight}: {glyphs?.FamilyNames.Values.First()} {glyphs?.Weight}");
                else problems.AddRange("áàâãéêíóôõúüçÁÀÂÃÉÊÍÓÔÕÚÇ×©".Where(ch => !glyphs.CharacterToGlyphMap.ContainsKey(ch)).Select(ch => $"{weight}: {ch}"));
            }
            var brand = new Typeface((FontFamily)Application.Current.FindResource("Font.Brand"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            if (!brand.TryGetGlyphTypeface(out var letters) || !letters.FamilyNames.Values.Contains("Red Hat Text") || "Versão:Version".Any(ch => !letters.CharacterToGlyphMap.ContainsKey(ch))) problems.Add("Font.Brand");
            return problems;
        });
        Assert.Empty(missing);
    }

    [Fact]
    public void Both_languages_have_every_text()
    {
        var problems = wpf.Run(() =>
        {
            var result = new List<string>();
            foreach (var folder in LocalizationService.Folders)
            {
                var keys = LocalizationService.Languages.Select(l => new ResourceDictionary { Source = new Uri($"pack://application:,,,/Trainer;component/{folder}/Strings.{l}.xaml") }.Keys.Cast<string>().ToHashSet()).ToList();
                result.AddRange(keys[0].Except(keys[1]).Concat(keys[1].Except(keys[0])));
            }
            var states = Enum.GetNames(typeof(ConnectionState)).SelectMany(s => (string[])[$"Connection.{s}", $"Connection.{s}.Detail"]);
            var mods = BloodDungeonFeatures.Create().SelectMany(f => (string[])[f.Metadata.NameKey, f.Metadata.DescriptionKey, f.Metadata.Category]);
            result.AddRange(states.Concat(mods).Where(k => Application.Current.TryFindResource(k) is null));
            return result;
        });
        Assert.Empty(problems);
    }

    [Theory]
    [InlineData(ConnectionState.Connected, "Jogo conectado", "Conectado automaticamente")]
    [InlineData(ConnectionState.Disconnected, "Desconectado", "Conexão automática pausada")]
    public void A_reflection_crosses_the_status_and_the_process_but_not_the_other_texts(ConnectionState state, string status, string detail)
    {
        string[] shining = [status, "BloodDungeon.exe", "25396"], still = [detail, "Processo do jogo:", "ID do processo:"];
        TrainerWindow? window = null;
        var texts = wpf.Run(() =>
        {
            window = Open(cover: null, state);
            return Descendants(window).OfType<CssText>().Where(t => shining.Contains(t.Text) || still.Contains(t.Text)).ToList();
        });
        Assert.Equal(6, texts.Count);
        var seen = texts.Select(_ => new HashSet<double>()).ToList();
        for (var i = 0; i < 45; i++)
        {
            wpf.Run(() =>
            {
                for (var t = 0; t < texts.Count; t++) seen[t].Add(((texts[t].Foreground as LinearGradientBrush)?.RelativeTransform as TranslateTransform)?.X ?? double.NaN);
                return texts.TrueForAll(t => t.Opacity == 1) ? 0 : throw new InvalidOperationException("The text faded");
            });
            Thread.Sleep(50);
        }
        var (animations, names) = wpf.Run(() => (SystemParameters.ClientAreaAnimation, texts.Select(t => t.Text).ToList()));
        wpf.Run(() => { window!.Close(); return 0; });
        for (var t = 0; t < texts.Count; t++)
        {
            var shines = animations && shining.Contains(names[t]);
            Assert.True(shines ? seen[t].Count > 10 && seen[t].Min() < -0.7 && seen[t].Max() == 1 : seen[t].Count == 1, $"{names[t]}: {string.Join(" ", seen[t])}");
        }
    }

    [Fact]
    public void A_light_runs_inside_the_bolt_of_the_logo_and_leaves_no_trace()
    {
        const int scale = 2, width = 160 * scale, height = 64 * scale; // only the logo
        TrainerWindow? window = null;
        BitmapSource Logo()
        {
            var image = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render((Visual)window!.Content);
            var result = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
            result.Freeze();
            return result;
        }
        var (still, animations) = wpf.Run(() =>
        {
            window = Open(cover: null);
            return (Pixels(Logo()), SystemParameters.ClientAreaAnimation); // the light starts only after 1.2 s
        });
        try
        {
            var (most, clean) = (0, 0);
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(4.2);)
            {
                Thread.Sleep(50);
                var image = wpf.Run(Logo);
                var (now, changed) = (Pixels(image), 0);
                for (var i = 0; i < now.Length; i += 3)
                {
                    if (Math.Abs(now[i] - still[i]) + Math.Abs(now[i + 1] - still[i + 1]) + Math.Abs(now[i + 2] - still[i + 2]) <= 6) continue;
                    changed++;
                    Assert.True(i / 3 % width < 51 * scale, "the light left the bolt");
                    Assert.True(still[i] > 18, "the light left the line of the bolt"); // the blue of the background
                }
                if (changed > most) Save(image, "logo-light.png");
                most = Math.Max(most, changed);
                if (changed == 0) clean++;
            }
            Assert.True(clean > 10, "the logo never rests");
            if (animations) Assert.True(most > 100, $"the light changed only {most} pixels");
            else Assert.Equal(0, most);
        }
        finally { wpf.Run(() => { window!.Close(); return 0; }); }
    }

    [Fact]
    public void The_badge_names_both_stores_in_the_green_of_Xbox()
    {
        var (text, back) = wpf.Run(() =>
        {
            var window = Open(cover: null);
            var badge = Descendants(window).OfType<CssText>().Single(t => t.Text?.Contains("Game Pass") == true);
            var found = (badge.Text, ((SolidColorBrush)((System.Windows.Controls.Border)VisualTreeHelper.GetParent(badge)).Background).Color.ToString());
            window.Close();
            return found;
        });
        Assert.Equal("MS Store | PC Game Pass", text);
        Assert.Equal("#FF107C10", back);
    }
    [Fact]
    public void The_window_has_the_name_of_the_product()
    {
        var window = wpf.Run(() => Open(cover: null));
        try { Assert.Equal("Blood Dungeon Trainer", wpf.Run(() => window.Title)); }
        finally { wpf.Run(() => { window.Close(); return 0; }); }
    }

    /// <summary>What nobody sees must not cost anything while the player is in the game.</summary>
    [Fact]
    public void Nothing_moves_while_the_window_is_minimized()
    {
        var (window, light, text, animations) = wpf.Run(() =>
        {
            var opened = Open(cover: null);
            return (opened, Descendants(opened).OfType<System.Windows.Shapes.Path>().Single(p => p.Name == "Head"),
                Descendants(opened).OfType<CssText>().First(t => t.Foreground is LinearGradientBrush), SystemParameters.ClientAreaAnimation);
        });
        (int Light, int Text) Positions()
        {
            var (lights, texts) = (new HashSet<double>(), new HashSet<double>());
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(4.2);)
            {
                wpf.Run(() => (lights.Add(light.StrokeDashOffset), texts.Add(((TranslateTransform)text.Foreground.RelativeTransform).X)));
                Thread.Sleep(50);
            }
            return (lights.Count, texts.Count);
        }
        try
        {
            wpf.Run(() => window.WindowState = WindowState.Minimized);
            wpf.Pump();
            Assert.Equal((1, 1), Positions());
            wpf.Run(() => window.WindowState = WindowState.Normal);
            wpf.Pump();
            var (lights, texts) = Positions();
            Assert.Equal((animations, animations), (lights > 10, texts > 10));
        }
        finally { wpf.Run(() => { window.Close(); return 0; }); }
    }

    [Fact]
    public void Cover_sits_left_of_the_name_and_leaves_its_place_without_a_picture()
    {
        var (card, name, alone, hidden) = wpf.Run(() =>
        {
            Rect Bounds(TrainerWindow w, FrameworkElement e) => e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));
            var plain = Open(cover: null);
            var without0 = plain.ActualHeight;
            plain.Close();
            var with = Open(SampleCover());
            var cover = Bounds(with, (FrameworkElement)with.FindName("CoverCard"));
            var version = Bounds(with, (FrameworkElement)with.FindName("GameVersion"));
            var badge = Bounds(with, Descendants(with).OfType<CssText>().First(t => t.Text == "MS Store | PC Game Pass"));
            Assert.True(Math.Abs(version.Left - (cover.Right + 16)) < 1 && version.Top > badge.Bottom && version.Bottom < cover.Bottom, $"{version} {badge} {cover}"); // below the name and the platform
            Assert.Equal(112, cover.Height, 0.5);
            Assert.Equal(with.ActualHeight, without0 + 18, 0.5); // only the header grows
            var title = Bounds(with, Descendants(with).OfType<CssText>().First(t => t.Text == "Blood Dungeon"));
            with.Close();
            var without = Open(cover: null);
            var titleAlone = Bounds(without, Descendants(without).OfType<CssText>().First(t => t.Text == "Blood Dungeon"));
            var gone = ((FrameworkElement)without.FindName("CoverCard")).Visibility;
            Assert.Contains(Descendants(without).OfType<CssText>(), t => t.Text == "1.0.20");
            without.Close();
            return (cover, title, titleAlone, gone);
        });
        Assert.Equal(25, card.Left, 0.5); // the same edge as the cards below
        Assert.Equal(card.Right + 16, name.Left, 0.5);
        Assert.True(card.Top <= name.Top && card.Bottom >= name.Bottom, $"{card} {name}");
        Assert.Equal(25, alone.Left, 0.5);
        Assert.Equal(Visibility.Collapsed, hidden);
    }

    [Theory]
    [InlineData(LocalizationService.Portuguese)]
    [InlineData(LocalizationService.English)]
    public void Action_buttons_stay_in_place_when_the_connection_changes(string language)
    {
        var places = wpf.Run(() => new[] { ConnectionState.Connected, ConnectionState.Disconnected }.Select(state =>
        {
            var window = Open(cover: null, state);
            wpf.Localization.SetLanguage(language);
            window.UpdateLayout();
            var bounds = Descendants(window).OfType<ActionButton>().Select(b => b.TransformToAncestor(window).TransformBounds(new Rect(b.RenderSize))).ToList();
            window.Close();
            return bounds;
        }).ToList());
        Assert.Equal(places[0], places[1]);
        Assert.Equal(places[0][0].Size, places[0][1].Size); // both the same size
    }

    [Theory]
    [InlineData(ConnectionState.Connected, 1, "Desconectar")]
    [InlineData(ConnectionState.Connected, 0, "Desconectar")]
    [InlineData(ConnectionState.Disconnected, 0, "Reconectar")]
    public void Action_buttons_show_what_they_do(ConnectionState state, int active, string connection)
    {
        var colours = wpf.Run(() =>
        {
            var window = Open(cover: null, state, active);
            var buttons = Descendants(window).OfType<ActionButton>().ToList();
            Color Back(ActionButton b) => ((SolidColorBrush)((System.Windows.Controls.Border)b.Template.FindName("Back", b)).Background).Color;
            Color Mark(ActionButton b) => ((SolidColorBrush)((System.Windows.Shapes.Path)b.Template.FindName("Mark", b)).Stroke).Color;
            var labels = buttons.Select(b => Descendants(b).OfType<CssText>().Single(t => t.IsVisible).Text).ToList();
            var normal = buttons.Select(b => (Back(b), Mark(b))).ToList();
            var image = new RenderTargetBitmap(768 * 2, (int)window.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
            image.Render((Visual)window.Content);
            Save(new CroppedBitmap(image, new Int32Rect(440 * 2, image.PixelHeight - 130 * 2, 328 * 2, 100 * 2)), $"buttons-{state}-{active}.png");
            var hover = buttons.Select(b =>
            {
                Hover(b);
                var result = (b.IsMouseOver, Look: (Back(b), Mark(b)));
                image.Clear();
                image.Render((Visual)window.Content);
                Save(new CroppedBitmap(image, new Int32Rect(440 * 2, image.PixelHeight - 130 * 2, 328 * 2, 100 * 2)), $"buttons-{state}-{active}-hover-{buttons.IndexOf(b)}.png");
                return result;
            }).ToList();
            System.Windows.Input.Mouse.Capture(null);
            // A border without colour would make the button look smaller while it is disabled.
            Assert.All(buttons, b => Assert.Equal(new Thickness(0), ((System.Windows.Controls.Border)b.Template.FindName("Back", b)).BorderThickness));
            var icons = buttons.Select(b => b.Icon?.ToString()).ToList();
            window.Close();
            return (labels, normal, hover, icons, enabled: buttons.Select(b => b.IsEnabled).ToList());
        });
        Color white = Color.FromRgb(0xF0, 0xF5, 0xF5), dark = Color.FromRgb(0x0D, 0x0F, 0x12);
        Assert.Equal(["Redefinir tudo", connection], colours.labels);
        Assert.Equal([(white, dark), (white, dark)], colours.normal);
        Assert.Equal([active > 0, true], colours.enabled);
        Assert.Equal(2, colours.icons.Distinct().Count());
        Assert.True(colours.hover[1].IsMouseOver);
        Assert.Equal(colours.normal, colours.hover.Select(h => h.Look)); // nothing changes under the mouse
    }

    /// <summary>A captured element counts as being under the mouse; the real pointer stays where it is.</summary>
    private static void Hover(FrameworkElement element)
    {
        System.Windows.Input.Mouse.Capture(element);
        System.Windows.Input.Mouse.Synchronize();
        element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private TrainerWindow Open(ImageSource? cover, ConnectionState state = ConnectionState.Connected, int active = 0)
    {
        wpf.Localization.SetLanguage(LocalizationService.Portuguese);
        var controller = new SampleController(BloodDungeonFeatures.Create()) { State = state, ActiveCount = active, Game = new DetectedGame(25396, "", new Version(1, 0, 20, 0), "BloodDungeon.exe") };
        var window = new TrainerWindow(new MainViewModel("Blood Dungeon", "1.0.0", controller, wpf.Localization, cover), 2000) { Left = -5000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static BitmapSource SampleCover() => BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr24, null, new byte[] { 40, 20, 90, 60, 30, 120, 0, 0, 60, 80, 30, 150, 60, 20, 0, 0 }, 8);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    [Fact]
    public void Captures_for_approval()
    {
        SampleController Real(ConnectionState state, GuardResult readiness = GuardResult.Ready) => new(BloodDungeonFeatures.Create()) 
            { State = state, Readiness = readiness, Game = state == ConnectionState.Connected ? new DetectedGame(25396, "", new Version(1, 0, 20, 0), "BloodDungeon.exe") : null };
        Capture(Real(ConnectionState.Connected), "trainer-en.png");
        Capture(Real(ConnectionState.Connected), "trainer-pt.png", LocalizationService.Portuguese);
        Capture(Real(ConnectionState.Connected, GuardResult.NoActiveRun), "state-connected-no-run.png", LocalizationService.Portuguese);
        Capture(Real(ConnectionState.WaitingForGame, GuardResult.NoActiveRun), "state-waiting.png", LocalizationService.Portuguese);
        Capture(Real(ConnectionState.Disconnected, GuardResult.NoActiveRun), "state-disconnected.png", LocalizationService.Portuguese);
        Capture(Real(ConnectionState.IncompatibleVersion, GuardResult.NoActiveRun), "state-incompatible.png", LocalizationService.Portuguese);
        Capture(Real(ConnectionState.Error, GuardResult.NoActiveRun), "state-error.png", LocalizationService.Portuguese);
        Assert.Equal(700, Capture(Real(ConnectionState.Connected), "short-screen.png", LocalizationService.Portuguese, height: 700).PixelHeight);
        foreach (var scale in (double[])[1.25, 1.5, 2])
        {
            var image = Capture(Real(ConnectionState.Connected), FormattableString.Invariant($"dpi-{scale * 100:0}.png"), scale: scale);
            Assert.Equal((int)(768 * scale), image.PixelWidth);
        }
    }

    private sealed class SampleFeature : Feature
    {
        public SampleFeature(FeatureMetadata metadata, bool on, double value) : base(metadata) => (IsEnabled, Value) = (on, value);
        public override bool Validate(IGameMemory memory) => true;
        public override bool Apply(IGameMemory memory) => true;
    }
}
