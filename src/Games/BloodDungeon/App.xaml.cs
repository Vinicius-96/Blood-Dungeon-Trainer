using System.Reflection;
using System.Windows;
using Trainer.Core.GameDetection;
using Trainer.Games.BloodDungeon.Compatibility;
using Trainer.Games.BloodDungeon.Features;
using Trainer.Native.Interop;
using Trainer.UI.Services;

namespace Trainer.Games.BloodDungeon;

/// <summary>Only what is specific to this game; everything else comes from the shared projects.</summary>
public partial class App : Application
{
    /// <summary>The package also has a launcher (gamelaunchhelper.exe). The tests with the real game use this same detector.</summary>
    public static IGameDetector CreateDetector() => new PackagedGameDetector(KnownBuilds.PackageFamilyName, "BloodDungeon.exe");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        TrainerHost.Run(this, new TrainerDefinition(
            Id: Program.GameId,
            GameName: "Blood Dungeon",
            Version: Assembly.GetExecutingAssembly().GetName().Version!,
            CreateDetector: CreateDetector,
            Memory: new NativeGameMemoryFactory(),
            Catalog: KnownBuilds.Catalog,
            CreateFeatures: BloodDungeonFeatures.Create,
            Guard: new RunGuard(),
            FindInstalled: () => InstalledPackage.Find(KnownBuilds.PackageFamilyName),
            CoverFile: "Square480x480Logo.png"));
    }
}
