using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.Games.BloodDungeon.Features;

/// <summary>
/// Multiplies the bones earned while it is on. Loose bones go straight to the wallet; basket bones
/// are counted during the run and paid out of that count later, so a payment is not a new gain.
/// Bones are the permanent currency: what was earned stays in the save.
/// </summary>
public sealed class BoneMultiplierFeature(FeatureMetadata metadata) : Feature(metadata)
{
    public const string Wallet = "Main.metaCurrency";
    public const string Basket = "global.bonesCollectedThisRun";
    public const double WalletLimit = 66666; // the limit GetBone itself applies

    private double? _wallet, _basket;
    private double _beingPaid;

    public override bool Validate(IGameMemory memory) => memory.TryRead(Wallet, out _) && memory.TryRead(Basket, out _);

    public override bool Apply(IGameMemory memory)
    {
        if (!memory.TryRead(Basket, out var basket) || !memory.TryRead(Wallet, out var wallet)) return false;
        var basketGain = basket - (_basket ?? basket);
        var walletGain = Math.Max(0, wallet - (_wallet ?? wallet));

        // The game lowers the count first and raises the wallet next, possibly after this read.
        _beingPaid += Math.Max(0, -basketGain);
        var paid = Math.Min(_beingPaid, walletGain);
        _beingPaid -= paid;

        var extra = Value - 1;
        (_basket, _wallet) = (basket, wallet);
        if (basketGain > 0) _basket = Add(memory, Basket, basket, basketGain * extra);
        if (walletGain > paid) _wallet = Add(memory, Wallet, wallet, Math.Min((walletGain - paid) * extra, Math.Max(0, WalletLimit - wallet)));
        return true;
    }

    public override void Revert(IGameMemory memory) => Forget();

    public override void Forget() => (_wallet, _basket, _beingPaid) = (null, null, 0);

    /// <summary>The value to compare with next time; a refused write is not retried, so nothing is counted twice.</summary>
    private static double Add(IGameMemory memory, string path, double current, double extra) =>
        extra > 0 && memory.TryWrite(path, current + extra) ? current + extra : current;
}
