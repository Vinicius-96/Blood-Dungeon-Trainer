using Trainer.Core.Configuration;
using Trainer.Core.GameDetection;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Games.BloodDungeon.Compatibility;
using Trainer.Games.BloodDungeon.Features;

namespace Trainer.Tests;

/// <summary>A killed trainer cannot undo its mods; the next one does, from the note left on disk.</summary>
public sealed class RestoreTests : IDisposable
{
    private static readonly DetectedGame Game = new(1234, KnownBuilds.PackageFamilyName, new Version(1, 0, 20, 0), "BloodDungeon.exe", 638_000_000_000_000_000);
    private static readonly string[] Temporary =
    [
        "ScoreKeeper.godMode", "@gamespeed", "global.cached_stats.dmg", "global.cached_stats.cooldown", "global.cached_stats.moveSpeed",
        "global.cached_stats.money", "global.cached_stats.luck", "global.cached_stats.blood", "global.cached_stats.jumps",
    ];

    private readonly string _root = TemporaryFolder.Create().FullName;
    private readonly FakeMemory _game = FakeMemory.InRun();
    private readonly Dictionary<string, double> _before;

    public RestoreTests() => _before = new(_game.Values);
    public void Dispose() => Directory.Delete(_root, true);

    private string Note => Path.Combine(_root, "games", "BloodDungeon.restore.json");
    private RestoreJournal Journal => new(new SettingsStore(_root, new NullLog()), Path.Combine("games", "BloodDungeon.restore"), new NullLog());

    /// <summary>A trainer that has just connected. Dropping it without Detach is what a kill looks like.</summary>
    private FeatureManager Connect(DetectedGame? game = null, IGameMemory? memory = null)
    {
        var mods = new FeatureManager(BloodDungeonFeatures.Create(), new RunGuard(), new NullLog());
        mods.Attach(Journal.Open(memory ?? _game, game ?? Game));
        return mods;
    }

    private void ConnectWithEverythingOnAndKill()
    {
        var mods = Connect();
        foreach (var f in mods.Features) Assert.True(mods.Enable(f.Metadata.Id));
        for (var i = 0; i < 3; i++) mods.Tick();
        Assert.All(Temporary, path => Assert.NotEqual(_before[path], _game.Values[path]));
    }

    [Fact]
    public void After_a_kill_the_next_trainer_puts_everything_back()
    {
        ConnectWithEverythingOnAndKill();
        Assert.True(File.Exists(Note));
        var mods = Connect();
        Assert.All(Temporary, path => Assert.Equal(_before[path], _game.Values[path], 9));
        Assert.False(File.Exists(Note));
        Assert.Equal(0, mods.ActiveCount);
        Assert.Equal(RunGuard.Mark, _game.Values["global.cheating"]); // the run stays off the leaderboard
        mods.SetValue("GameSpeed", 2);
        Assert.Equal(120, _game.Values["@gamespeed"]);
        mods.Disable("GameSpeed");
        Assert.Equal(60, _game.Values["@gamespeed"]);
    }

    /// <summary>The player may have used some of the jumps before the trainer was opened again.</summary>
    [Theory]
    [InlineData(99)]
    [InlineData(94)]
    [InlineData(1)]
    public void Air_jumps_left_by_a_kill_are_taken_back(double left)
    {
        ConnectWithEverythingOnAndKill();
        _game.Values["Player.doubleJumpsLeft"] = left;
        Connect().Tick();
        Assert.Equal(0, _game.Values["Player.doubleJumpsLeft"]);
        Assert.False(File.Exists(Note));
    }

    [Fact]
    public void Air_jumps_left_by_a_kill_wait_for_the_player_to_come_back()
    {
        ConnectWithEverythingOnAndKill();
        (_game.Paused, _game.PlayerSeen) = (true, false);
        var mods = Connect();
        for (var i = 0; i < 20; i++) mods.Tick();
        Assert.Equal(99, _game.Values["Player.doubleJumpsLeft"]);
        Assert.True(File.Exists(Note));
        mods.Detach(); // closed normally, still without having reached the player
        Assert.True(File.Exists(Note));
        mods = Connect();
        _game.Paused = false;
        for (var i = 0; i < 2; i++) mods.Tick();
        Assert.Equal(0, _game.Values["Player.doubleJumpsLeft"]);
        Assert.False(File.Exists(Note));
    }

    [Fact]
    public void Jumps_of_the_player_are_not_taken_with_the_ones_of_the_mod()
    {
        _game.Values["global.cached_stats.jumps"] = 2;
        ConnectWithEverythingOnAndKill();
        _game.Values["Player.doubleJumpsLeft"] = 1; // the game had already cut them
        Connect().Tick();
        Assert.Equal(1, _game.Values["Player.doubleJumpsLeft"]);
        Assert.Equal(2, _game.Values["global.cached_stats.jumps"]);
        Assert.False(File.Exists(Note));
    }

    [Fact]
    public void The_mod_can_be_used_again_while_the_old_jumps_are_still_there()
    {
        ConnectWithEverythingOnAndKill();
        (_game.Paused, _game.PlayerSeen) = (true, false);
        var mods = Connect();
        Assert.True(mods.Enable("InfiniteJumps"));
        _game.Paused = false;
        for (var i = 0; i < 5; i++) mods.Tick();
        Assert.Equal(99, _game.Values["Player.doubleJumpsLeft"]);
        mods.Disable("InfiniteJumps");
        for (var i = 0; i < 5; i++) mods.Tick();
        Assert.Equal(0, _game.Values["Player.doubleJumpsLeft"]);
        Assert.False(File.Exists(Note));
    }

    [Fact]
    public void A_value_that_vanished_with_the_run_is_let_go_in_the_next_one()
    {
        var mods = Connect();
        mods.Enable("GodMode");
        var run = _game.Values.Where(v => v.Key.StartsWith("ScoreKeeper.")).ToList();
        foreach (var (path, _) in run) _game.Values.Remove(path);
        for (var i = 0; i < 10; i++) mods.Tick();
        Assert.Equal(0, mods.ActiveCount);
        foreach (var (path, value) in run) _game.Values[path] = value;
        _game.Values["ScoreKeeper.godMode"] = 0;
        for (var i = 0; i < 3; i++) mods.Tick();
        Assert.Equal(0, _game.Values["ScoreKeeper.godMode"]);
        Assert.False(File.Exists(Note));
    }

    [Fact]
    public void What_was_granted_stays_after_a_kill()
    {
        ConnectWithEverythingOnAndKill();
        Connect();
        Assert.Equal((900, 9, 9), (_game.Values["global.treasureCollectedThisRun"], _game.Values["global.reRollsLeft"], _game.Values["global.banishesLeft"]));
    }

    [Fact]
    public void Values_the_game_replaced_are_left_alone()
    {
        ConnectWithEverythingOnAndKill();
        _game.Values["global.cached_stats.dmg"] = 1.4;
        _game.Values["global.cached_stats.jumps"] = 1;
        Connect();
        Assert.Equal(1.4, _game.Values["global.cached_stats.dmg"]);
        Assert.Equal(1, _game.Values["global.cached_stats.jumps"]);
        Assert.Equal(60, _game.Values["@gamespeed"]);
    }

    [Theory]
    [InlineData(99, 638_000_000_000_000_000)]
    [InlineData(1234, 638_000_000_000_000_001)] // Windows reuses process ids
    [InlineData(1234, 0)]
    public void The_note_only_counts_for_the_same_run_of_the_game(int processId, long startedAt)
    {
        ConnectWithEverythingOnAndKill();
        var values = new Dictionary<string, double>(_game.Values);
        Connect(Game with { ProcessId = processId, StartedAt = startedAt });
        Assert.Equal(values, _game.Values);
        Assert.False(File.Exists(Note));
    }

    [Fact]
    public void The_original_follows_upgrades_picked_while_the_mod_is_on()
    {
        var mods = Connect();
        mods.SetValue("DamageMultiplier", 5);
        _game.Values["global.cached_stats.dmg"] = 1.2;
        mods.Tick();
        Assert.Equal(6, _game.Values["global.cached_stats.dmg"], 9);
        Connect();
        Assert.Equal(1.2, _game.Values["global.cached_stats.dmg"], 9);
    }

    private RestoreGuard Guard(Action? opened = null, long startedAt = 638_000_000_000_000_000) =>
        new(new SettingsStore(_root, new NullLog()), Path.Combine("games", "BloodDungeon.restore"), new Factory(_game, opened), _ => startedAt, new NullLog());

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_kill_the_guard_undoes_everything_at_once(bool paused)
    {
        ConnectWithEverythingOnAndKill();
        using var guard = Guard();
        guard.Watch();
        _game.Paused = paused;
        guard.Watch();
        guard.Finish(() => false);
        Assert.All(Temporary, path => Assert.Equal(_before[path], _game.Values[path], 9));
        Assert.Equal(0, _game.Values["Player.doubleJumpsLeft"]);
        Assert.Equal(RunGuard.Mark, _game.Values["global.cheating"]);
        Assert.Equal(900, _game.Values["global.treasureCollectedThisRun"]);
        Assert.False(File.Exists(Note));
    }

    /// <summary>The note already has the new value, but the game still has the previous one of the same mods.</summary>
    [Fact]
    public void A_kill_right_after_a_lost_write_leaves_nothing_behind()
    {
        var mods = Connect();
        mods.SetValue("DamageMultiplier", 5);
        var before = _game.Values["global.cached_stats.dmg"];
        mods.Enable("OneHitKill");
        _game.Values["global.cached_stats.dmg"] = before;
        Connect();
        Assert.Equal(_before["global.cached_stats.dmg"], _game.Values["global.cached_stats.dmg"], 9);
        Assert.False(File.Exists(Note));
    }

    [Fact]
    public void The_guard_undoes_everything_even_on_the_upgrade_screen()
    {
        foreach (var (path, value) in _before.Where(v => v.Key.StartsWith("global.cached_stats."))) _game.Compared[path] = value + 0.05;
        for (var round = 0; round < 25; round++)
        {
            var mods = Connect();
            foreach (var f in mods.Features) Assert.True(mods.Enable(f.Metadata.Id));
            using var guard = Guard();
            guard.Watch();
            guard.Finish(() => false);
            Assert.All(Temporary, path => Assert.Equal(_before[path], _game.Values[path], 9));
            Assert.False(File.Exists(Note));
        }
    }

    [Fact]
    public void The_guard_only_reads_while_the_trainer_runs()
    {
        ConnectWithEverythingOnAndKill();
        var values = new Dictionary<string, double>(_game.Values);
        using var guard = Guard();
        for (var i = 0; i < 20; i++) guard.Watch();
        Assert.Equal(values, _game.Values);
        Assert.True(File.Exists(Note));
    }

    [Fact]
    public void The_guard_leaves_the_game_alone_after_a_normal_close()
    {
        var opened = 0;
        using var guard = Guard(() => opened++);
        guard.Watch();
        Assert.Equal(0, opened); // no mod was on, so there is no reason to open the game
        var mods = Connect();
        mods.Enable("GodMode");
        guard.Watch();
        mods.Detach();
        _game.Values["ScoreKeeper.godMode"] = 1; // the game's own choice from now on
        guard.Finish(() => false);
        Assert.Equal((1, 1), (_game.Values["ScoreKeeper.godMode"], opened));
    }

    [Theory]
    [InlineData(true, 638_000_000_000_000_000)] // a new trainer is already open and does it itself
    [InlineData(false, 638_000_000_000_000_001)] // Windows gave the id to another program
    [InlineData(false, 0)]
    public void The_guard_steps_back_when_it_is_not_its_turn(bool trainerIsBack, long startedAt)
    {
        ConnectWithEverythingOnAndKill();
        var values = new Dictionary<string, double>(_game.Values);
        using var guard = Guard(startedAt: startedAt);
        guard.Watch();
        guard.Finish(() => trainerIsBack);
        Assert.Equal(values, _game.Values);
        Assert.True(File.Exists(Note));
    }

    private sealed class CountingLog : ILog
    {
        public int Written;
        public void Write(LogLevel level, string source, string message, Exception? error = null) => Interlocked.Increment(ref Written);
    }

    /// <summary>The trainer writes the note while the guard, another program, reads it.</summary>
    [Fact]
    public async Task Reading_the_note_never_stops_the_trainer_from_changing_it()
    {
        var log = new CountingLog();
        var store = new SettingsStore(_root, log);
        using var stop = new CancellationTokenSource();
        var readers = Enumerable.Range(0, 2).Select(_ => Task.Run(() => { while (!stop.IsCancellationRequested) new SettingsStore(_root, log).Load<RestoreNote>("note"); })).ToArray();
        for (var i = 1; i <= 400; i++)
        {
            store.Save("note", new RestoreNote { ProcessId = i });
            Assert.Equal(i, store.Load<RestoreNote>("note").ProcessId);
            if (i % 4 == 0) { store.Delete("note"); Assert.False(store.Exists("note")); }
        }
        stop.Cancel();
        await Task.WhenAll(readers);
        Assert.Equal(0, log.Written);
    }

    [Fact]
    public void Turning_the_mods_off_leaves_no_note()
    {
        var mods = Connect();
        foreach (var f in mods.Features) mods.Enable(f.Metadata.Id);
        Assert.True(File.Exists(Note));
        _game.Values["global.cached_stats.dmg"] = 1.4; // replaced by the game just before
        _game.Values["global.cached_stats.jumps"] = 1;
        mods.ResetAll();
        Assert.False(File.Exists(Note));
        Assert.Equal(1.4, _game.Values["global.cached_stats.dmg"]);
        Assert.Equal(1, _game.Values["global.cached_stats.jumps"]);
    }

    [Fact]
    public void Closing_the_game_leaves_no_note()
    {
        var memory = Journal.Open(_game, Game);
        var mods = new FeatureManager(BloodDungeonFeatures.Create(), new RunGuard(), new NullLog());
        mods.Attach(memory);
        mods.Enable("GameSpeed");
        Assert.True(File.Exists(Note));
        _game.Ended = true;
        mods.Detach();
        memory.Dispose();
        Assert.False(File.Exists(Note));
        Assert.True(_game.Disposed);
    }

    [Fact]
    public void The_note_is_written_before_the_game_changes()
    {
        var mods = Connect(memory: new WatchedWrite(_game, "@gamespeed", () => Assert.Contains("@gamespeed", File.ReadAllText(Note))));
        mods.Enable("GameSpeed");
        Assert.Equal(120, _game.Values["@gamespeed"]);
    }

    [Fact]
    public void A_write_the_game_refuses_is_not_noted()
    {
        var mods = Connect(memory: new WatchedWrite(_game, "@gamespeed", () => { }, refuse: true));
        Assert.False(mods.Enable("GameSpeed"));
        Assert.False(File.Exists(Note));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("{}")]
    [InlineData("""{ "ProcessId": 1234, "StartedAt": 638000000000000000, "Values": null }""")]
    [InlineData("""{ "ProcessId": 1234, "StartedAt": 638000000000000000, "Values": { "Gone.x": { "Original": 1, "Written": 2 } } }""")]
    public void A_damaged_note_changes_nothing(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Note)!);
        File.WriteAllText(Note, content);
        var mods = Connect();
        Assert.Equal(_before, _game.Values);
        Assert.True(mods.Enable("GodMode"));
    }

    [Fact]
    public void Failed_reads_do_not_stop_the_restoring()
    {
        ConnectWithEverythingOnAndKill();
        (_game.HideNextRead, _game.HideAfterWrite) = ("@gamespeed", "ScoreKeeper.godMode");
        Connect();
        Assert.Equal((60, 0), (_game.Values["@gamespeed"], _game.Values["ScoreKeeper.godMode"]));
    }

    [Fact]
    public async Task The_session_restores_when_it_connects()
    {
        ConnectWithEverythingOnAndKill();
        await using var session = new TrainerSession(new Detector(), new Factory(_game), KnownBuilds.Catalog,
            new FeatureManager(BloodDungeonFeatures.Create(), new RunGuard(), new NullLog()), new NullLog(),
            TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(5), Journal);
        session.Start();
        for (var i = 0; i < 400 && session.State != ConnectionState.Connected; i++) await Task.Delay(5);
        Assert.Equal(ConnectionState.Connected, session.State);
        Assert.All(Temporary, path => Assert.Equal(_before[path], _game.Values[path], 9));
    }

    private sealed class Detector : IGameDetector { public DetectedGame? Find() => Game; }
    private sealed class Factory(FakeMemory game, Action? opened = null) : IGameMemoryFactory
    {
        public IGameMemory Open(int processId) { opened?.Invoke(); return game; }
    }

    private sealed class WatchedWrite(FakeMemory game, string watched, Action onWrite, bool refuse = false) : GameMemory
    {
        public override bool IsAlive => game.IsAlive;
        public override ImageIdentity Image => game.Image;
        public override bool TryRead(string path, out double value) => game.TryRead(path, out value);
        public override bool TryWrite(string path, double value)
        {
            if (path != watched) return game.TryWrite(path, value);
            onWrite();
            return !refuse && game.TryWrite(path, value);
        }
        public override void Dispose() => game.Dispose();
    }
}
