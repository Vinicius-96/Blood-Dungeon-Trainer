using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Trainer.Core.Compatibility;
using Trainer.Core.Configuration;
using Trainer.Core.GameDetection;
using Trainer.Core.Hotkeys;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Core.Sounds;
using Trainer.UI.ViewModels;
using Trainer.UI.Views;

namespace Trainer.UI.Services;

/// <summary>Everything a new trainer has to provide.</summary>
public sealed record TrainerDefinition(
    string Id, string GameName, Version Version,
    Func<IGameDetector> CreateDetector, IGameMemoryFactory Memory, CompatibilityCatalog Catalog,
    Func<IReadOnlyList<Feature>> CreateFeatures, ISessionGuard Guard, Func<InstalledPackage?> FindInstalled, string CoverFile);

/// <summary>Wires the shared services together and owns their lifetime.</summary>
public sealed partial class TrainerHost
{
    private readonly TrainerSession _session;
    private readonly SettingsStore _settings;
    private readonly GameSettings _gameSettings;
    private readonly LocalizationService _localization;
    private readonly TrainerWindow _window;
    private readonly DispatcherTimer _focusTimer;
    private readonly FileLog _log;
    private readonly SoundPlayerService _sounds;
    private readonly SoundCues _cues;
    private readonly string _gameFile;
    private readonly MainViewModel _viewModel;
    private Mutex? _instance;
    private HotkeyManager? _hotkeys;
    private bool _stopped;

    public static void Run(Application app, TrainerDefinition trainer)
    {
        var instance = new Mutex(true, RestoreGuard.MutexName(trainer.Id), out var first);
        if (!first)
        {
            instance.Dispose();
            app.Shutdown();
            return;
        }
        var host = new TrainerHost(app, trainer) { _instance = instance };
        app.MainWindow = host._window;
        host._window.Show();
        RestoreGuard.Start(host._log);
        host._session.Start();
        // Drawing the cards leaves tens of megabytes of finished buffers behind; give them back once.
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => 
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, true, true);
        });
    }

    private TrainerHost(Application app, TrainerDefinition trainer)
    {
        var root = SettingsStore.DefaultRoot;
        _log = new FileLog(System.IO.Path.Combine(root, "logs"), trainer.Id);
        _log.Info("App", $"{trainer.GameName} trainer {trainer.Version} starting");
        app.DispatcherUnhandledException += (_, e) =>
        {
            _log.Error("App", "Unhandled failure", e.Exception);
            StopSession(); // the trainer is about to close, so the game must not keep the mods
        };

        LicenseFiles.Write(root, _log);
        _settings = new SettingsStore(root, _log);
        _gameFile = System.IO.Path.Combine("games", trainer.Id);
        _gameSettings = _settings.Load<GameSettings>(_gameFile);
        var global = _settings.Load<GlobalSettings>("settings");

        _localization = new LocalizationService(app.Resources);
        _localization.SetLanguage(global.Language ?? LocalizationService.SystemLanguage(System.Globalization.CultureInfo.CurrentUICulture));
        _localization.Changed += () => _settings.Save("settings", new GlobalSettings { Language = _localization.Language });

        var features = new FeatureManager(trainer.CreateFeatures(), trainer.Guard, _log);
        _session = new TrainerSession(trainer.CreateDetector(), trainer.Memory, trainer.Catalog, features, _log,
            journal: new RestoreJournal(_settings, RestoreGuard.NoteName(trainer.Id), _log));
        _sounds = new SoundPlayerService(_log);
        _cues = new SoundCues(_session, _sounds.Play);
        var installed = trainer.FindInstalled();
        _viewModel = new MainViewModel(trainer.GameName, trainer.Version.ToString(3), _session, _localization,
            CoverArt.Load([System.IO.Path.Combine(root, _gameFile + ".cover.png"), installed is null ? null : System.IO.Path.Combine(installed.Folder, trainer.CoverFile)], _log), installed?.Version);
        _window = new TrainerWindow(_viewModel);
        RestorePosition();
        _window.SourceInitialized += (_, _) => SetUpHotkeys();
        _window.Closing += (_, _) => Shutdown();
        _window.Closed += (_, _) => // the game has its values back and the window is gone, so nobody waits for the sound
        {
            _sounds.PlayToEnd(SoundCue.Disconnected);
            _sounds.Dispose();
        };
        _focusTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => UpdateHotkeys(), app.Dispatcher);
    }

    private void SetUpHotkeys()
    {
        var source = (HwndSource)PresentationSource.FromVisual(_window)!;
        _hotkeys = new HotkeyManager(new Win32HotkeyRegistrar(source.Handle), _log);
        foreach (var feature in _session.Features) _hotkeys.Bind(feature.Metadata.Id, feature.Metadata.Hotkey);
        source.AddHook((nint _, int message, nint id, nint _, ref bool handled) =>
        {
            if (message == Win32HotkeyRegistrar.WmHotkey && _hotkeys.Resolve((int)id) is { } feature)
            {
                _session.Toggle(feature);
                handled = true;
            }
            return IntPtr.Zero;
        });
    }

    /// <summary>Hotkeys are taken from Windows only while a run is on and the game or trainer is in front.</summary>
    private void UpdateHotkeys()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var front);
        _hotkeys?.SetActive(_session is { State: ConnectionState.Connected, Readiness: GuardResult.Ready }
            && (front == _session.Game?.ProcessId || front == Environment.ProcessId));
    }

    private void RestorePosition()
    {
        if (_gameSettings is not { WindowLeft: { } left, WindowTop: { } top }) { _window.WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
        // Keeps the window reachable if a monitor was removed.
        _window.WindowStartupLocation = WindowStartupLocation.Manual;
        _window.Left = Math.Clamp(left, SystemParameters.VirtualScreenLeft, Math.Max(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 200));
        _window.Top = Math.Clamp(top, SystemParameters.VirtualScreenTop, Math.Max(SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - _window.Height));
    }

    private void Shutdown()
    {
        _focusTimer.Stop();
        _hotkeys?.Dispose();
        var bounds = _window.RestoreBounds;
        if (!bounds.IsEmpty) (_gameSettings.WindowLeft, _gameSettings.WindowTop) = (bounds.Left, bounds.Top);
        _settings.Save(_gameFile, _gameSettings);
        _viewModel.Dispose();
        _cues.Dispose(); // closing has one sound, played at the very end
        StopSession();
        _log.Info("App", "Closed");
        _instance?.Dispose();
    }

    /// <summary>Undoes the mods and disconnects; safe to call twice.</summary>
    private void StopSession()
    {
        if (_session is null || _stopped) return;
        _stopped = true;
        Task.Run(async () => await _session.DisposeAsync()).Wait(TimeSpan.FromSeconds(3));
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int processId);
}
