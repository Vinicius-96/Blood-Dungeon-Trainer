using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.Games.BloodDungeon.Features;

/// <summary>
/// Endless jumps in the air. Every frame the game copies the jumps stat into the player's maximum and,
/// in some places, cuts what is left down to it, so the stat has to be held as well as the remaining
/// jumps. It does not cut them everywhere: measured in a run, five of them could still be used after
/// only the stat was put back. That is why both are undone, even with the game paused.
/// </summary>
public sealed class InfiniteJumpsFeature(FeatureMetadata metadata) : Feature(metadata)
{
    public const string Stat = "global.cached_stats.jumps";
    public const string Left = "Player.doubleJumpsLeft"; // absent while the player is away
    private const string LeftEvenPaused = "~" + Left;
    private const double Held = 99;

    private double? _original;

    public override bool Validate(IGameMemory memory) => memory.TryRead(Stat, out _);

    public override bool Apply(IGameMemory memory)
    {
        if (!memory.TryRead(Stat, out var stat)) return false;
        if (stat != Held && !memory.TryReadSteady(Stat, out stat)) return false;
        if (stat != Held)
        {
            _original = stat; // the game recalculated it, perhaps with a new upgrade
            if (!memory.TryHold(Stat, Held, stat) || !memory.TryReadSteady(Stat, out stat) || stat != Held) return false;
        }
        // Not checked: the game may still cut this one down before its next frame; the next pass fills it again.
        if (memory.TryRead(Left, out var left) && left < Held) memory.TryHold(Left, Held, _original ?? 0, spent: true);
        return true;
    }

    public override void Revert(IGameMemory memory)
    {
        if (_original is not { } natural) return;
        Insist(() =>
        {
            if (!memory.TryReadSteady(Stat, out var stat)) return false;
            if (stat != Held) natural = stat;
            return memory.TryRelease(Stat, natural);
        });
        // Read again after writing: the game may have been taking one jump off at that very moment.
        Insist(() =>
        {
            if (!memory.TryRead(LeftEvenPaused, out var left)) return memory.TryRelease(LeftEvenPaused, natural);
            if (left <= natural) return memory.TryRelease(LeftEvenPaused, left);
            memory.TryWrite(LeftEvenPaused, natural);
            return false;
        });
        Forget();
    }

    public override void Forget() => _original = null;
}
