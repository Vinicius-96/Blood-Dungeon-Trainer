using Trainer.Core.Compatibility;
using Trainer.Core.ProcessManagement;

namespace Trainer.Games.BloodDungeon.Compatibility;

public static class KnownBuilds
{
    public const string PackageFamilyName = "59831MesshofLLC.BloodDungeon_qar5mgcjpahcy";

    public static CompatibilityCatalog Catalog { get; } = new(
    [
        new GameBuild(new Version(1, 0, 20, 0), new ImageIdentity(0x6B1B6E21, 0x1E2C000), new DateTime(2026, 12, 27)),
    ]);
}
