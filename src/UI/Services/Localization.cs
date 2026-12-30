using System.Globalization;
using System.Windows;
using Trainer.UI.Controls;

namespace Trainer.UI.Services;

/// <summary>Swaps the string dictionaries at run time; everything bound by key updates instantly.</summary>
public sealed class LocalizationService
{
    public const string English = "en-US", Portuguese = "pt-BR";
    public static IReadOnlyList<string> Languages { get; } = [English, Portuguese];

    private readonly ResourceDictionary _host;
    private readonly string[] _folders;
    private readonly List<ResourceDictionary> _current = [];

    /// <summary>Texts of the interface, then the ones of the game.</summary>
    public static IReadOnlyList<string> Folders { get; } = ["UI/Localization", "Localization"];

    /// <param name="folders">Folders that carry <c>Strings.{language}.xaml</c>; later ones win.</param>
    public LocalizationService(ResourceDictionary host, params string[] folders)
    {
        (_host, _folders) = (host, folders.Length > 0 ? folders : [.. Folders]);
        SetLanguage(English);
    }

    public string Language { get; private set; } = "";
    public event Action? Changed;

    public static string SystemLanguage(CultureInfo culture) => culture.TwoLetterISOLanguageName == "pt" ? Portuguese : English;

    public void SetLanguage(string language)
    {
        if (!Languages.Contains(language) || language == Language) return;
        var next = _folders.Select(folder => new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Trainer;component/{folder}/Strings.{language}.xaml", UriKind.Absolute),
        }).ToList();
        foreach (var dictionary in next) _host.MergedDictionaries.Add(dictionary);
        foreach (var dictionary in _current) _host.MergedDictionaries.Remove(dictionary);
        _current.Clear();
        _current.AddRange(next);
        Language = language;
        Changed?.Invoke();
    }

    public string this[string key] => _current.AsEnumerable().Reverse().Select(d => d[key]).OfType<string>().FirstOrDefault() ?? key;
}

/// <summary>Binds text to a localization key that comes from data.</summary>
public static class Localized
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached("Key", typeof(string), typeof(Localized),
        new PropertyMetadata(null, (d, e) => Bind(d, CssText.TextProperty, e.NewValue)));
    public static readonly DependencyProperty NameKeyProperty = DependencyProperty.RegisterAttached("NameKey", typeof(string), typeof(Localized),
        new PropertyMetadata(null, (d, e) => Bind(d, System.Windows.Automation.AutomationProperties.NameProperty, e.NewValue)));

    public static readonly DependencyProperty HelpKeyProperty = DependencyProperty.RegisterAttached("HelpKey", typeof(string), typeof(Localized),
        new PropertyMetadata(null, (d, e) => Bind(d, System.Windows.Automation.AutomationProperties.HelpTextProperty, e.NewValue)));

    public static string? GetHelpKey(DependencyObject d) => (string?)d.GetValue(HelpKeyProperty);
    public static void SetHelpKey(DependencyObject d, string? value) => d.SetValue(HelpKeyProperty, value);
    public static string? GetKey(DependencyObject d) => (string?)d.GetValue(KeyProperty);
    public static void SetKey(DependencyObject d, string? value) => d.SetValue(KeyProperty, value);
    public static string? GetNameKey(DependencyObject d) => (string?)d.GetValue(NameKeyProperty);
    public static void SetNameKey(DependencyObject d, string? value) => d.SetValue(NameKeyProperty, value);

    private static void Bind(DependencyObject d, DependencyProperty property, object? key)
    {
        if (d is FrameworkElement element && key is string name) element.SetResourceReference(property, name);
    }
}
