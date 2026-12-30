using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.UI.Services;

namespace Trainer.UI.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed class RelayCommand(Action<object?> execute) : ICommand
{
    event EventHandler? ICommand.CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
}

public enum ConnectionIcon { Check, Wait, Alert }

public sealed class FeatureViewModel : ObservableObject
{
    private readonly ITrainerController _controller;
    private readonly Feature _feature;
    private bool _isOn, _canUse;
    private int _step;

    public FeatureViewModel(Feature feature, ITrainerController controller)
    {
        (_feature, _controller) = (feature, controller);
        ToggleCommand = new RelayCommand(_ => { _controller.Toggle(Id); Refresh(CanUse); });
        Refresh(false);
    }

    public string Id => _feature.Metadata.Id;
    public string NameKey => _feature.Metadata.NameKey;
    public string DescriptionKey => _feature.Metadata.DescriptionKey;
    public string Hotkey => _feature.Metadata.Hotkey.Label;
    public bool HasValue => _feature.Metadata.Type == FeatureType.Multiplier;
    public int LastStep => Math.Max(1, _feature.Metadata.Values.Count - 1);
    public ICommand ToggleCommand { get; }
    public bool IsOn { get => _isOn; private set => Set(ref _isOn, value); }
    public bool CanUse { get => _canUse; private set => Set(ref _canUse, value); }
    public string ValueText => _feature.Metadata.Values.Count == 0 ? "" : _feature.Metadata.Values[_step].ToString("0.##", CultureInfo.CurrentUICulture) + "×";

    public int Step
    {
        get => _step;
        set
        {
            if (value == _step || value < 0 || value > LastStep) return;
            _controller.SetValue(Id, _feature.Metadata.Values[value]);
            Refresh(CanUse);
        }
    }

    public void Refresh(bool canUse)
    {
        CanUse = canUse;
        IsOn = _feature.IsEnabled;
        if (!HasValue) return;
        _step = Math.Max(0, _feature.Metadata.Values.ToList().IndexOf(_feature.Value));
        Raise(nameof(Step));
        Raise(nameof(ValueText));
    }
}

/// <summary>A language as shown to the player; the code keeps the form that Windows and the settings use.</summary>
public sealed record LanguageViewModel(string Code)
{
    public string Label => Code.ToUpperInvariant();
}

public sealed record CategoryViewModel(string NameKey, IReadOnlyList<FeatureViewModel> Features);

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly ITrainerController _controller;
    private readonly LocalizationService _localization;
    private readonly Dispatcher _dispatcher;
    private readonly Version? _installedVersion;
    private int _refreshQueued;

    public MainViewModel(string gameName, string version, ITrainerController controller, LocalizationService localization, ImageSource? cover = null, Version? installedVersion = null)
    {
        (GameName, Version, _controller, _localization, Cover, _installedVersion) = (gameName, version, controller, localization, cover, installedVersion);
        _dispatcher = Dispatcher.CurrentDispatcher;
        Categories = new ReadOnlyCollection<CategoryViewModel>([.. controller.Features
            .GroupBy(f => f.Metadata.Category)
            .Select(g => new CategoryViewModel(g.Key, [.. g.Select(f => new FeatureViewModel(f, controller))]))]);
        ResetCommand = new RelayCommand(_ => _controller.ResetAll());
        ConnectionCommand = new RelayCommand(_ => { if (IsPaused) _controller.Reconnect(); else _controller.Disconnect(); });
        LanguageCommand = new RelayCommand(language => _localization.SetLanguage((string)language!));
        _controller.Changed += QueueRefresh;
        _localization.Changed += OnLanguageChanged;
        Refresh();
    }

    public string GameName { get; }
    public string Version { get; }

    /// <summary>Null hides the cover.</summary>
    public ImageSource? Cover { get; }

    /// <summary>Version of the connected game or, without one, of the installed game; null hides it.</summary>
    public string? GameVersion => (_controller.Game?.PackageVersion ?? _installedVersion)?.ToString(3);
    public IReadOnlyList<CategoryViewModel> Categories { get; }
    public IReadOnlyList<LanguageViewModel> Languages { get; } = [.. LocalizationService.Languages.Select(l => new LanguageViewModel(l))];
    public string LanguageLabel => new LanguageViewModel(_localization.Language).Label;
    public ICommand ResetCommand { get; }
    public ICommand ConnectionCommand { get; }
    public ICommand LanguageCommand { get; }

    public string StatusKey => $"Connection.{_controller.State}";
    public string DetailKey => _controller is { State: ConnectionState.Connected, Readiness: not GuardResult.Ready }
        ? $"Connection.Connected.{_controller.Readiness}"
        : $"Connection.{_controller.State}.Detail";
    public ConnectionIcon Icon => _controller.State switch
    {
        ConnectionState.Connected => ConnectionIcon.Check,
        ConnectionState.IncompatibleVersion or ConnectionState.AccessDenied or ConnectionState.Error => ConnectionIcon.Alert,
        _ => ConnectionIcon.Wait,
    };
    public bool IsPaused => _controller.State == ConnectionState.Disconnected;
    public bool CanReset => _controller is { State: ConnectionState.Connected, ActiveCount: > 0 };
    public string ConnectionActionKey => IsPaused ? "Action.Reconnect" : "Action.Disconnect";
    public string ActiveCount => _controller.ActiveCount.ToString(CultureInfo.InvariantCulture);
    public bool HasProcess => _controller.Game is not null;
    public string ProcessName => _controller.Game?.ExecutableName ?? "";
    public string ProcessId => _controller.Game?.ProcessId.ToString(CultureInfo.InvariantCulture) ?? "";
    public string TotalText => $" {_localization["Status.Of"]} {_controller.Features.Count}";

    public void Dispose()
    {
        _controller.Changed -= QueueRefresh;
        _localization.Changed -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
    {
        Raise(nameof(LanguageLabel));
        Raise(nameof(TotalText));
    }

    private void QueueRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 0) _dispatcher.BeginInvoke(Refresh);
    }

    private void Refresh()
    {
        Interlocked.Exchange(ref _refreshQueued, 0);
        var canUse = _controller is { State: ConnectionState.Connected, Readiness: GuardResult.Ready };
        foreach (var feature in Categories.SelectMany(c => c.Features)) feature.Refresh(canUse);
        foreach (var name in (string[])[nameof(StatusKey), nameof(DetailKey), nameof(Icon), nameof(IsPaused), nameof(CanReset), nameof(ConnectionActionKey), nameof(ActiveCount),
            nameof(GameVersion), nameof(HasProcess), nameof(ProcessName), nameof(ProcessId)])
            Raise(name);
    }
}
