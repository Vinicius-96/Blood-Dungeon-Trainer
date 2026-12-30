using System.Collections.Concurrent;
using Trainer.Core.GameDetection;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Core.Sounds;
using Trainer.Games.BloodDungeon.Compatibility;
using Trainer.Games.BloodDungeon.Features;
using Trainer.UI.Services;

namespace Trainer.Tests;

public sealed class SoundTests : IAsyncLifetime
{
    private sealed class Detector : IGameDetector { public volatile DetectedGame? Game; public DetectedGame? Find() => Game; }
    private sealed class Factory : IGameMemoryFactory
    {
        public FakeMemory? Last;
        public IGameMemory Open(int processId) => Last = FakeMemory.InRun();
    }

    private static readonly DetectedGame Game = new(1234, KnownBuilds.PackageFamilyName, new Version(1, 0, 20, 0), "BloodDungeon.exe");
    private readonly Detector _detector = new() { Game = Game };
    private readonly Factory _factory = new();
    private readonly ConcurrentQueue<SoundCue> _heard = new();
    private readonly TrainerSession _session;
    private readonly SoundCues _cues;

    public SoundTests()
    {
        var features = new FeatureManager(BloodDungeonFeatures.Create(), new RunGuard(), new NullLog());
        _session = new TrainerSession(_detector, _factory, KnownBuilds.Catalog, features, new NullLog(), TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(5));
        _cues = new SoundCues(_session, _heard.Enqueue);
    }

    /// <summary>Waits for the sounds and then a little longer, so an extra one would be noticed.</summary>
    private async Task Heard(params SoundCue[] expected)
    {
        for (var i = 0; i < 400 && _heard.Count < expected.Length; i++) await Task.Delay(5);
        await Task.Delay(60);
        Assert.Equal(expected, _heard);
        while (_heard.TryDequeue(out _)) { }
    }

    private async Task Connect()
    {
        _session.Start();
        await Heard(SoundCue.Connected);
    }

    [Fact]
    public async Task Waiting_for_the_game_is_silent()
    {
        _detector.Game = null;
        _session.Start();
        _session.ResetAll();
        await Heard();
    }

    [Fact]
    public async Task Each_mod_turned_on_or_off_is_heard()
    {
        await Connect();
        _session.Toggle("GodMode");
        await Heard(SoundCue.ModOn);
        _session.Toggle("InfiniteOxygen");
        await Heard(SoundCue.ModOn);
        _session.Toggle("GodMode");
        await Heard(SoundCue.ModOff);
    }

    [Fact]
    public async Task A_multiplier_is_heard_only_when_it_turns_on_or_off()
    {
        await Connect();
        _session.SetValue("DamageMultiplier", 2);
        await Heard(SoundCue.ModOn);
        _session.SetValue("DamageMultiplier", 5);
        await Heard();
        _session.SetValue("DamageMultiplier", 1);
        await Heard(SoundCue.ModOff);
    }

    [Fact]
    public async Task Reset_does_nothing_without_a_mod_on()
    {
        await Connect();
        _session.ResetAll();
        await Heard();
        _session.Toggle("GodMode");
        await Heard(SoundCue.ModOn);
        _session.ResetAll();
        await Heard(SoundCue.Reset);
        _session.ResetAll();
        await Heard();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Reset_has_one_sound_of_its_own(int mods)
    {
        await Connect();
        foreach (var id in new[] { "GodMode", "InfiniteOxygen", "InfiniteMoney" }.Take(mods)) _session.Toggle(id);
        await Heard([.. Enumerable.Repeat(SoundCue.ModOn, mods)]);
        _session.ResetAll();
        await Heard(SoundCue.Reset);
    }

    [Fact]
    public async Task Disconnecting_with_mods_on_has_only_its_own_sound()
    {
        await Connect();
        _session.Toggle("GodMode");
        await Heard(SoundCue.ModOn);
        _session.Disconnect();
        await Heard(SoundCue.Disconnected);
        _session.Reconnect();
        await Heard(SoundCue.Connected);
    }

    [Fact]
    public async Task Closing_the_game_with_mods_on_sounds_as_a_disconnection()
    {
        await Connect();
        _session.Toggle("GodMode");
        await Heard(SoundCue.ModOn);
        _detector.Game = null;
        _factory.Last!.Ended = true;
        await Heard(SoundCue.Disconnected);
    }

    [Fact]
    public async Task A_mod_that_the_game_refuses_is_silent()
    {
        await Connect();
        _factory.Last!.Values.Clear();
        _session.Toggle("GodMode");
        await Heard();
    }

    [Fact]
    public async Task Nothing_is_heard_after_the_trainer_starts_closing()
    {
        await Connect();
        _cues.Dispose();
        _session.Disconnect();
        await Heard();
    }

    [Theory]
    [InlineData(SoundCue.Connected)]
    [InlineData(SoundCue.Disconnected)]
    [InlineData(SoundCue.ModOn)]
    [InlineData(SoundCue.ModOff)]
    [InlineData(SoundCue.Reset)]
    public void Every_sound_is_short_and_neither_too_loud_nor_silent(SoundCue cue)
    {
        using var stream = SoundPlayerService.Open(cue);
        using var player = new System.Media.SoundPlayer(stream);
        player.Load(); // refuses a broken file
        stream.Position = 44;
        using var reader = new BinaryReader(stream);
        var samples = new List<int>();
        while (stream.Position + 1 < stream.Length) samples.Add(reader.ReadInt16());
        Assert.InRange(samples.Count / 44100.0, 0.1, 1.0);
        Assert.InRange(samples.Max(Math.Abs) / 32767.0, 0.3, 0.4);
        Assert.InRange(Math.Abs(samples[^1]), 0, 3);
    }

    /// <summary>The trainer ends right after its last sound, so that one must not be cut.</summary>
    [Fact]
    public void The_sound_of_closing_is_played_to_its_end()
    {
        if (waveOutGetNumDevs() == 0) return; // no sound device: nothing to wait for
        using var sounds = new Trainer.UI.Services.SoundPlayerService(new NullLog());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        sounds.PlayToEnd(SoundCue.Disconnected);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0.5, 3);
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint waveOutGetNumDevs();

    /// <summary>Windows reads the sound while it plays, so the .NET memory manager must not move it.</summary>
    [Fact]
    public void Sounds_stay_in_place_while_they_play()
    {
        var garbage = new List<byte[]>();
        var sounds = new List<byte[]>();
        foreach (var cue in Enum.GetValues(typeof(SoundCue)).Cast<SoundCue>())
        {
            for (var i = 0; i < 50; i++) garbage.Add(new byte[90_000]);
            sounds.Add(SoundPlayerService.Load(cue));
        }
        var before = sounds.Select(Address).ToList();
        garbage.Clear();
        GC.Collect(2, GCCollectionMode.Forced, true, true); // the trainer does this right after it opens
        Assert.Equal(before, sounds.Select(Address));

        static nint Address(byte[] data) => System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(data, 0);
    }

    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync() => await _session.DisposeAsync();
}
