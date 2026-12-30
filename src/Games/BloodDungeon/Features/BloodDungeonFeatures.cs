using Trainer.Core.Hotkeys;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.Games.BloodDungeon.Features;

/// <summary>Variables below were identified in build 1.0.20.0.</summary>
public static class BloodDungeonFeatures
{
    public const string PlayerCombat = "Category.PlayerCombat";
    public const string ItemsProgression = "Category.ItemsProgression";

    // Below the 999 that completes the "rich" quest, so the mod does not unlock it by itself.
    private const double MoneyFloor = 900;
    private const double StockFloor = 9;
    private const double NoCooldownFactor = 20;
    private const double LuckFactor = 5;
    private const double OneHitFactor = 10000;
    private static readonly double[] OneToTen = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    public static IReadOnlyList<Feature> Create()
    {
        // The game divides weapon cooldown by this value, so both mods below share it.
        var fireRate = new ScaledVariable("global.cached_stats.cooldown");
        var damage = new ScaledVariable("global.cached_stats.dmg");
        return
        [
            new KeepAtLeastFeature(FeatureMetadata.Toggle("InfiniteHealth", PlayerCombat, HotkeyGesture.Num(1)),
                "ScoreKeeper.hits", m => Read(m, "ScoreKeeper.hitsMax")),
            new HoldValueFeature(FeatureMetadata.Toggle("GodMode", PlayerCombat, HotkeyGesture.Num(2)),
                "ScoreKeeper.godMode", 1),
            new KeepAtLeastFeature(FeatureMetadata.Toggle("InfiniteOxygen", PlayerCombat, HotkeyGesture.Num(3)),
                "Player.oxygen", m => Read(m, "global.oxygenMax"), mayBeAbsent: true), // Player comes and goes during a run
            new ScaleFeature(FeatureMetadata.Multiplier("DamageMultiplier", PlayerCombat, HotkeyGesture.Num(4), OneToTen), damage),
            new ScaleFeature(FeatureMetadata.Multiplier("AttackSpeed", PlayerCombat, HotkeyGesture.Num(5), OneToTen), fireRate),
            new ScaleFeature(FeatureMetadata.Toggle("NoCooldown", PlayerCombat, HotkeyGesture.Num(6)), fireRate, NoCooldownFactor),
            new ScaleFeature(FeatureMetadata.Toggle("OneHitKill", PlayerCombat, HotkeyGesture.Num(7)), damage, OneHitFactor),
            new ScaleFeature(FeatureMetadata.Multiplier("MoveSpeed", PlayerCombat, HotkeyGesture.Num(8), OneToTen),
                new ScaledVariable("global.cached_stats.moveSpeed")),
            new InfiniteJumpsFeature(FeatureMetadata.Toggle("InfiniteJumps", PlayerCombat, HotkeyGesture.Num(9))),

            new KeepAtLeastFeature(FeatureMetadata.Toggle("InfiniteMoney", ItemsProgression, HotkeyGesture.Ctrl(1)),
                "global.treasureCollectedThisRun", _ => MoneyFloor),
            new ScaleFeature(FeatureMetadata.Toggle("SuperLuck", ItemsProgression, HotkeyGesture.Ctrl(2)),
                new ScaledVariable("global.cached_stats.luck"), LuckFactor),
            new ScaleFeature(FeatureMetadata.Multiplier("ExpMultiplier", ItemsProgression, HotkeyGesture.Ctrl(3), OneToTen),
                new ScaledVariable("global.cached_stats.blood")),
            new KeepAtLeastFeature(FeatureMetadata.Toggle("InfiniteRerolls", ItemsProgression, HotkeyGesture.Ctrl(4)),
                "global.reRollsLeft", _ => StockFloor),
            new KeepAtLeastFeature(FeatureMetadata.Toggle("InfiniteBanishes", ItemsProgression, HotkeyGesture.Ctrl(5)),
                "global.banishesLeft", _ => StockFloor),
            new ScaleFeature(FeatureMetadata.Multiplier("GameSpeed", ItemsProgression, HotkeyGesture.Ctrl(6), OneToTen),
                new ScaledVariable("@gamespeed")),
            new ScaleFeature(FeatureMetadata.Multiplier("MoneyMultiplier", ItemsProgression, HotkeyGesture.Ctrl(7), OneToTen),
                new ScaledVariable("global.cached_stats.money")),
            new BoneMultiplierFeature(FeatureMetadata.Multiplier("BoneMultiplier", ItemsProgression, HotkeyGesture.Ctrl(8), OneToTen)),
        ];
    }

    private static double? Read(IGameMemory memory, string path) => memory.TryRead(path, out var value) ? value : null;
}

/// <summary>
/// Mods only work inside a normal run. The run is flagged with the game's own <c>cheating</c>
/// variable, which makes the game skip the leaderboard upload.
/// </summary>
/// <remarks>
/// In build 1.0.20.0 only two places read the variable: <c>UploadRunScore</c> sends the score when it
/// equals zero, and <c>RunFinished_Draw_0</c> writes "cheats detected" when it is above 0.5. A value
/// in between keeps the score off the leaderboard without the notice.
/// </remarks>
public sealed class RunGuard : ISessionGuard
{
    public const double Mark = 0.25;

    public GuardResult Check(IGameMemory memory)
    {
        if (!memory.TryRead("ScoreKeeper.hits", out _)) return GuardResult.NoActiveRun;
        return memory.TryRead("global.daily", out var daily) && daily == 0 ? GuardResult.Ready : GuardResult.RestrictedMode;
    }

    public bool MarkModified(IGameMemory memory) =>
        memory.TryRead("global.cheating", out var flag)
        && (flag == Mark || (memory.TryWrite("global.cheating", Mark) && memory.TryRead("global.cheating", out flag) && flag == Mark));
}
