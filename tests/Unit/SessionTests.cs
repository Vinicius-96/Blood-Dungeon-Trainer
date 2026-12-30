using Trainer.Core.Compatibility;
using Trainer.Core.Configuration;
using Trainer.Core.GameDetection;
using Trainer.Core.Hotkeys;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Games.BloodDungeon.Compatibility;
using Trainer.Games.BloodDungeon.Features;

namespace Trainer.Tests;

public sealed class SessionTests : IAsyncLifetime
{
    private sealed class Detector : IGameDetector { public volatile DetectedGame? Game; public DetectedGame? Find() => Game; }
    private sealed class Factory : IGameMemoryFactory
    {
        public Func<FakeMemory> Create = FakeMemory.InRun;
        public FakeMemory? Last;
        public int Opened;
        public IGameMemory Open(int processId) { Opened++; return Last = Create(); }
    }

    private static readonly DetectedGame Game = new(1234, KnownBuilds.PackageFamilyName, new Version(1, 0, 20, 0), "BloodDungeon.exe");
    private readonly Detector _detector = new();
    private readonly Factory _factory = new();
    private readonly TrainerSession _session;

    public SessionTests()
    {
        var features = new FeatureManager(BloodDungeonFeatures.Create(), new RunGuard(), new NullLog());
        _session = new TrainerSession(_detector, _factory, KnownBuilds.Catalog, features, new NullLog(), TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(5));
    }

    private async Task Until(ConnectionState state)
    {
        for (var i = 0; i < 400 && _session.State != state; i++) await Task.Delay(5);
        Assert.Equal(state, _session.State);
    }

    [Fact]
    public async Task Trainer_first_then_game_closes_and_restarts()
    {
        _session.Start();
        await Until(ConnectionState.WaitingForGame);
        _detector.Game = Game;
        await Until(ConnectionState.Connected);
        Assert.Equal(Game, _session.Game);
        _session.Toggle("GodMode");
        Assert.Equal(1, _session.ActiveCount);
        var old = _factory.Last!;
        _detector.Game = null;
        old.Ended = true;
        await Until(ConnectionState.WaitingForGame);
        Assert.True(old.Disposed);
        Assert.Null(_session.Game);
        Assert.Equal(0, _session.ActiveCount);
        _detector.Game = Game with { ProcessId = 99 };
        await Until(ConnectionState.Connected);
        Assert.Equal(99, _session.Game?.ProcessId);
        Assert.Equal(0, _session.ActiveCount);
    }

    [Fact]
    public async Task Manual_disconnect_stays_disconnected_until_reconnect()
    {
        _detector.Game = Game;
        _session.Start();
        await Until(ConnectionState.Connected);
        _session.Toggle("GodMode");
        var memory = _factory.Last!;
        _session.Disconnect();
        Assert.Equal(ConnectionState.Disconnected, _session.State);
        Assert.Equal(0, memory.Values["ScoreKeeper.godMode"]);
        Assert.True(memory.Disposed);
        await Task.Delay(60);
        Assert.Equal(ConnectionState.Disconnected, _session.State);
        _session.Reconnect();
        await Until(ConnectionState.Connected);
        Assert.Equal(0, _session.ActiveCount);
    }

    [Fact]
    public async Task Unknown_build_is_refused_without_writing()
    {
        _factory.Create = () => new FakeMemory { Build = new ImageIdentity(1, 2), Values = { ["global.cheating"] = 0 } };
        _detector.Game = Game;
        _session.Start();
        await Until(ConnectionState.IncompatibleVersion);
        await Task.Delay(40);
        Assert.Equal(1, _factory.Opened);
        _session.Toggle("GodMode");
        Assert.Equal(0, _session.ActiveCount);
        Assert.Equal(0, _factory.Last!.Values["global.cheating"]);
    }

    [Fact]
    public async Task Updated_game_is_refused_without_opening_it()
    {
        _detector.Game = Game with { PackageVersion = new Version(1, 0, 21, 0) };
        _session.Start();
        await Until(ConnectionState.IncompatibleVersion);
        Assert.Equal(0, _factory.Opened);
    }

    [Fact]
    public async Task Access_denied_is_reported()
    {
        _factory.Create = () => throw new UnauthorizedAccessException();
        _detector.Game = Game;
        _session.Start();
        await Until(ConnectionState.AccessDenied);
        _session.Disconnect();
        Assert.Equal(ConnectionState.Disconnected, _session.State);
    }

    [Fact]
    public async Task Unexpected_failure_recovers()
    {
        _factory.Create = () => throw new InvalidOperationException();
        _detector.Game = Game;
        _session.Start();
        await Until(ConnectionState.Error);
        _factory.Create = FakeMemory.InRun;
        await Until(ConnectionState.Connected);
    }

    [Fact]
    public async Task Closing_restores_the_game()
    {
        _detector.Game = Game;
        _session.Start();
        await Until(ConnectionState.Connected);
        _session.SetValue("GameSpeed", 3);
        Assert.Equal(180, _factory.Last!.Values["@gamespeed"]);
        await _session.DisposeAsync();
        Assert.Equal(60, _factory.Last.Values["@gamespeed"]);
    }

    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync() { try { await _session.DisposeAsync(); } catch (ObjectDisposedException) { } }
}

public class SupportTests
{
    private sealed class Registrar(params uint[] taken) : IHotkeyRegistrar
    {
        public HashSet<int> Held { get; } = [];
        public Dictionary<int, (HotkeyModifiers, uint)> Asked { get; } = [];
        public bool Register(int id, HotkeyGesture g)
        {
            Asked[id] = (g.Modifiers, g.VirtualKey);
            return !(g.Modifiers == HotkeyModifiers.None && taken.Contains(g.VirtualKey)) && Held.Add(id);
        }
        public void Unregister(int id) => Held.Remove(id);
    }

    [Fact]
    public void Hotkeys_are_unique_registered_only_when_active_and_released()
    {
        var registrar = new Registrar(0x61);
        var hotkeys = new HotkeyManager(registrar, new NullLog());
        foreach (var f in BloodDungeonFeatures.Create()) hotkeys.Bind(f.Metadata.Id, f.Metadata.Hotkey);
        Assert.Empty(registrar.Held);
        hotkeys.SetActive(true);
        Assert.Equal(24, registrar.Held.Count); // 9 with Num, 8 with Ctrl in both rows of numbers, one key taken
        Assert.Equal(["Num 1"], hotkeys.Conflicts);
        Assert.Equal("GodMode", hotkeys.Resolve(2));
        hotkeys.Dispose();
        Assert.Empty(registrar.Held);
        Assert.Null(hotkeys.Resolve(2));
        Assert.Throws<InvalidOperationException>(() => hotkeys.Bind("Other", HotkeyGesture.Num(1)));
    }

    [Fact]
    public void The_game_is_chosen_among_the_processes_of_its_package()
    {
        DetectedGame Named(int id, string name) => new(id, "Family", new Version(1, 0), name);
        DetectedGame game = Named(7, "BloodDungeon.exe"), launcher = Named(3, "gamelaunchhelper.exe");
        Assert.Equal(game, PackagedGameDetector.Choose([launcher, game], "BloodDungeon.exe"));
        Assert.Equal(game, PackagedGameDetector.Choose([game, launcher], "blooddungeon.exe"));
        Assert.Equal(launcher, PackagedGameDetector.Choose([launcher], "BloodDungeon.exe")); // a renamed game is still reported
        Assert.Equal(launcher, PackagedGameDetector.Choose([launcher, game], null));
        Assert.Null(PackagedGameDetector.Choose([], "BloodDungeon.exe"));
    }

    [Fact]
    public void Ctrl_works_with_both_rows_of_numbers()
    {
        var registrar = new Registrar();
        using var hotkeys = new HotkeyManager(registrar, new NullLog());
        var mods = BloodDungeonFeatures.Create().Select(f => f.Metadata).ToList();
        foreach (var mod in mods) hotkeys.Bind(mod.Id, mod.Hotkey);
        hotkeys.SetActive(true);
        string? Pressed(HotkeyModifiers modifiers, uint key) =>
            registrar.Asked.Where(a => a.Value == (modifiers, key) && registrar.Held.Contains(a.Key)).Select(a => hotkeys.Resolve(a.Key)).SingleOrDefault();
        foreach (var digit in Enumerable.Range(1, 9)) Assert.Equal(mods[digit - 1].Id, Pressed(HotkeyModifiers.None, (uint)(0x60 + digit)));
        foreach (var digit in Enumerable.Range(1, 8))
        {
            Assert.Equal(mods[8 + digit].Id, Pressed(HotkeyModifiers.Control, (uint)(0x30 + digit)));
            Assert.Equal(mods[8 + digit].Id, Pressed(HotkeyModifiers.Control, (uint)(0x60 + digit)));
        }
        Assert.Empty(hotkeys.Conflicts);
        hotkeys.SetActive(false);
        Assert.Empty(registrar.Held);
    }

    [Fact]
    public void Package_names_are_parsed()
    {
        var id = PackagedGameDetector.Parse("59831MesshofLLC.BloodDungeon_1.0.20.0_x64__qar5mgcjpahcy");
        Assert.Equal((KnownBuilds.PackageFamilyName, new Version(1, 0, 20, 0)), id);
        Assert.Null(PackagedGameDetector.Parse("something"));
    }

    [Fact]
    public void Settings_round_trip_and_survive_corruption()
    {
        var root = TemporaryFolder.Create().FullName;
        try
        {
            var store = new SettingsStore(root, new NullLog());
            store.Save("settings", new GlobalSettings { Language = "pt-BR" });
            Assert.Equal("pt-BR", store.Load<GlobalSettings>("settings").Language);
            File.WriteAllText(Path.Combine(root, "settings.json"), "{ broken");
            Assert.Null(store.Load<GlobalSettings>("settings").Language);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Log_rotates()
    {
        var root = TemporaryFolder.Create().FullName;
        try
        {
            var log = new FileLog(root, "test", maxBytes: 200, keep: 2);
            for (var i = 0; i < 30; i++) log.Info("Test", $"line {i} with some text");
            Assert.Equal(3, Directory.GetFiles(root).Length);
        }
        finally { Directory.Delete(root, true); }
    }
}
