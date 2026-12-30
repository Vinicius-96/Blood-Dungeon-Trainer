using Trainer.Core.Compatibility;
using Trainer.Core.GameDetection;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;

namespace Trainer.Core.ProcessManagement;

/// <summary>What the interface needs from the trainer.</summary>
public interface ITrainerController
{
    ConnectionState State { get; }
    GuardResult Readiness { get; }
    IReadOnlyList<Feature> Features { get; }
    int ActiveCount { get; }

    /// <summary>The connected game; null while there is no connection.</summary>
    DetectedGame? Game { get; }

    /// <summary>Raised from any thread.</summary>
    event Action? Changed;

    void Toggle(string featureId);
    void SetValue(string featureId, double value);
    void ResetAll();
    void Disconnect();
    void Reconnect();
}

/// <summary>Detects the game, keeps the connection and drives the mods from one background loop.</summary>
public sealed class TrainerSession : ITrainerController
{
    private const string Source = "Connection";
    private const int SearchesSkippedAfterFailure = 5;
    private readonly IGameDetector _detector;
    private readonly IGameMemoryFactory _factory;
    private readonly CompatibilityCatalog _catalog;
    private readonly FeatureManager _features;
    private readonly ILog _log;
    private readonly RestoreJournal? _journal;
    private readonly TimeSpan _searchInterval;
    private readonly TimeSpan _tickInterval;
    private readonly ConnectionStateMachine _state = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Lock _gate = new();
    private IGameMemory? _memory;
    private int? _refusedProcess;
    private int _searchesToSkip;
    private bool _paused;
    private Task _loop = Task.CompletedTask;

    public TrainerSession(IGameDetector detector, IGameMemoryFactory factory, CompatibilityCatalog catalog,
        FeatureManager features, ILog log, TimeSpan? searchInterval = null, TimeSpan? tickInterval = null, RestoreJournal? journal = null)
    {
        (_detector, _factory, _catalog, _features, _log, _journal) = (detector, factory, catalog, features, log, journal);
        _searchInterval = searchInterval ?? TimeSpan.FromSeconds(1);
        _tickInterval = tickInterval ?? TimeSpan.FromMilliseconds(33);
        _state.Changed += (from, to) => { log.Info(Source, $"{from} -> {to}"); Changed?.Invoke(); };
        _features.Changed += () => Changed?.Invoke();
        _features.WasReset += () => WasReset?.Invoke();
    }

    public event Action? Changed;

    /// <summary>All mods were turned off on request; raised before <see cref="Changed"/>.</summary>
    public event Action? WasReset;
    public ConnectionState State => _state.Current;
    public GuardResult Readiness => _features.Readiness;
    public IReadOnlyList<Feature> Features => _features.Features;
    public int ActiveCount => _features.ActiveCount;
    public DetectedGame? Game { get; private set; }

    public void Start()
    {
        lock (_gate) _state.MoveTo(ConnectionState.Detecting);
        _loop = Task.Run(RunAsync);
    }

    public void Toggle(string featureId) => _features.Toggle(featureId);
    public void SetValue(string featureId, double value) => _features.SetValue(featureId, value);
    public void ResetAll() => _features.ResetAll();

    public void Disconnect()
    {
        lock (_gate)
        {
            if (_paused) return;
            _paused = true;
            _state.MoveTo(ConnectionState.Disconnecting);
            Close();
            _state.MoveTo(ConnectionState.Disconnected);
        }
    }

    public void Reconnect()
    {
        lock (_gate)
        {
            if (!_paused) return;
            _paused = false;
            _refusedProcess = null;
            _searchesToSkip = 0;
            _state.MoveTo(ConnectionState.Detecting);
        }
        if (_wake.CurrentCount == 0) _wake.Release();
    }

    public async Task DisposeAsync()
    {
        _stop.Cancel();
        await _loop;
        lock (_gate) Close();
        _features.Dispose();
        _stop.Dispose();
        _wake.Dispose();
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            bool connected;
            lock (_gate)
            {
                try { Step(); }
                catch (Exception e)
                {
                    _log.Error(Source, "Unexpected failure", e);
                    Close();
                    _searchesToSkip = SearchesSkippedAfterFailure;
                    if (!_paused) _state.MoveTo(ConnectionState.Error);
                }
                connected = _memory is not null;
            }
            try { await _wake.WaitAsync(connected ? _tickInterval : _searchInterval, _stop.Token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private void Step()
    {
        if (_paused) return;
        if (_memory is not null)
        {
            if (_memory.IsAlive) { _features.Tick(); return; }
            Close();
            _state.MoveTo(ConnectionState.WaitingForGame);
            return;
        }

        if (_searchesToSkip > 0) { _searchesToSkip--; return; }
        var game = _detector.Find();
        if (game is null)
        {
            _refusedProcess = null;
            _state.MoveTo(ConnectionState.WaitingForGame);
            return;
        }
        if (game.ProcessId == _refusedProcess) return;
        if (!ConnectionStateMachine.CanMove(State, ConnectionState.Connecting)) _state.MoveTo(ConnectionState.WaitingForGame);
        _state.MoveTo(ConnectionState.Connecting);
        Connect(game);
    }

    private void Connect(DetectedGame game)
    {
        IGameMemory? memory = null;
        try
        {
            // An unknown version is refused before its memory is opened.
            if (_catalog.KnowsVersion(game.PackageVersion)) memory = _factory.Open(game.ProcessId);
            if (memory is null || _catalog.Match(game, memory.Image) is null)
            {
                _log.Warn(Source, $"Unknown build {game.PackageVersion}, {memory?.Image.ToString() ?? "not opened"}; mods stay unavailable");
                Refuse(ConnectionState.IncompatibleVersion);
                return;
            }
            if (_journal is not null) memory = _journal.Open(memory, game);
            _features.Attach(memory);
            (_memory, memory) = (memory, null);
            Game = game;
            _log.Info(Source, $"Connected to {game.PackageFamilyName} {game.PackageVersion}");
            _state.MoveTo(ConnectionState.Connected);
        }
        catch (UnauthorizedAccessException e)
        {
            _log.Warn(Source, "Access denied", e);
            Refuse(ConnectionState.AccessDenied);
        }
        catch (NotSupportedException e)
        {
            // The runtime may still be starting; the next search tries again.
            _log.Warn(Source, "Game structures not found", e);
            _searchesToSkip = SearchesSkippedAfterFailure;
            _state.MoveTo(ConnectionState.WaitingForGame);
        }
        finally { memory?.Dispose(); }

        void Refuse(ConnectionState state)
        {
            _refusedProcess = game.ProcessId;
            _state.MoveTo(state);
        }
    }

    private void Close()
    {
        Game = null;
        if (_memory is null) return;
        _features.Detach();
        _memory.Dispose();
        _memory = null;
    }
}
