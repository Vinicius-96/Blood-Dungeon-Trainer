using Trainer.Core.GameDetection;
using Trainer.Games.BloodDungeon;
using Trainer.Games.BloodDungeon.Compatibility;
using Trainer.Native.Interop;

namespace Trainer.Tests;

/// <summary>Skipped, never passed, when the game is not running.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (App.CreateDetector().Find() is null) Skip = "Blood Dungeon is not running";
    }
}

/// <summary>Read-only checks against the real game.</summary>
public class LiveGameTests
{
    private static DetectedGame Game => App.CreateDetector().Find()!;

    [LiveFact]
    public void Detects_the_store_package() => Assert.True(KnownBuilds.Catalog.KnowsVersion(Game.PackageVersion), Game.ToString());

    [LiveFact]
    public void Opens_and_recognises_the_build()
    {
        using var memory = NativeGameMemory.Open(Game.ProcessId);
        Assert.True(memory.IsAlive);
        Assert.NotNull(KnownBuilds.Catalog.Match(Game, memory.Image));
    }

    [LiveFact]
    public void Reads_the_variables_that_always_exist()
    {
        using var memory = NativeGameMemory.Open(Game.ProcessId);
        foreach (var path in (string[])["global.cheating", "global.daily", "global.oxygenMax", "global.reRollsLeft", "global.banishesLeft",
            "global.treasureCollectedThisRun", "global.cached_stats.dmg", "global.cached_stats.blood", "global.cached_stats.cooldown", "@gamespeed"])
            Assert.True(memory.TryRead(path, out var value) && double.IsFinite(value), path);
        Assert.False(memory.TryRead("global.this_does_not_exist", out _));
    }
}
