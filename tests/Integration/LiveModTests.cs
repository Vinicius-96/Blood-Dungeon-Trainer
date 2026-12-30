using System.Diagnostics;
using System.Globalization;
using Trainer.Core.GameDetection;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Games.BloodDungeon;
using Trainer.Games.BloodDungeon.Compatibility;
using Trainer.Games.BloodDungeon.Features;
using Trainer.Native.Interop;

namespace Trainer.Tests;

/// <summary>Writes to the real game, so it only runs when asked for with TRAINER_LIVE_WRITE=1, inside a normal run.</summary>
public sealed class LiveWriteFactAttribute : FactAttribute
{
    public LiveWriteFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("TRAINER_LIVE_WRITE") != "1") Skip = "Set TRAINER_LIVE_WRITE=1 to let this test write to the game";
        else if (new LiveFactAttribute().Skip is { } reason) Skip = reason;
    }
}

public class LiveModTests
{
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(1);

    private static readonly (string Id, string Path, bool Restores)[] Mods =
    [
        ("InfiniteHealth", "ScoreKeeper.hits", false), ("GodMode", "ScoreKeeper.godMode", true),
        ("InfiniteOxygen", "Player.oxygen", false), ("DamageMultiplier", "global.cached_stats.dmg", true),
        ("AttackSpeed", "global.cached_stats.cooldown", true), ("NoCooldown", "global.cached_stats.cooldown", true),
        ("InfiniteMoney", "global.treasureCollectedThisRun", false), ("SuperLuck", "global.cached_stats.luck", true),
        ("ExpMultiplier", "global.cached_stats.blood", true), ("InfiniteRerolls", "global.reRollsLeft", false),
        ("InfiniteBanishes", "global.banishesLeft", false), ("GameSpeed", "@gamespeed", true),
        ("OneHitKill", "global.cached_stats.dmg", true), ("MoveSpeed", "global.cached_stats.moveSpeed", true),
        ("MoneyMultiplier", "global.cached_stats.money", true), ("BoneMultiplier", "Main.metaCurrency", true),
        ("InfiniteJumps", "global.cached_stats.jumps", true),
    ];

    /// <summary>Each mod is turned on for a second and off again; the report has the values seen.</summary>
    [LiveWriteFact]
    public void Every_mod_holds_and_is_undone()
    {
        var game = App.CreateDetector().Find()!;
        using var memory = NativeGameMemory.Open(game.ProcessId);
        Assert.NotNull(KnownBuilds.Catalog.Match(game, memory.Image));
        var report = new List<string> { "mod | before | on (min..max) | off | result" };
        var failed = new List<string>();
        var log = new FileLog(Path.Combine(AppContext.BaseDirectory, "live"), "live-mods");
        using var manager = new FeatureManager(BloodDungeonFeatures.Create(), new RunGuard(), log);
        manager.Attach(memory);
        Assert.True(manager.Readiness == GuardResult.Ready, $"Start a normal run first ({manager.Readiness})");

        foreach (var (id, path, restores) in Mods)
        {
            double Read() => memory.TryRead(path, out var value) ? value : double.NaN;
            var before = Read();
            var enabled = manager.Enable(id);
            var seen = new List<double>();
            for (var clock = Stopwatch.StartNew(); enabled && clock.Elapsed < Hold; Thread.Sleep(33)) { manager.Tick(); seen.Add(Read()); }
            var stayedOn = enabled && manager.ActiveCount == 1;
            var flagged = memory.TryRead("global.cheating", out var flag) && flag == RunGuard.Mark;
            manager.Disable(id);
            var after = Read();
            var ok = stayedOn && flagged && seen.TrueForAll(double.IsFinite) && (!restores || Math.Abs(after - before) < 1e-6);
            if (!ok) failed.Add(id);
            report.Add(FormattableString.Invariant(
                $"{id} | {before} | {(seen.Count > 0 ? $"{seen.Min()}..{seen.Max()}" : "not on")} | {after} | {(ok ? "ok" : "FAILED")}"));
        }
        var file = Path.Combine(AppContext.BaseDirectory, "live", "live-mods-report.txt");
        File.WriteAllLines(file, report);
        Assert.True(failed.Count == 0, string.Join(Environment.NewLine, report));
    }
}
