using Trainer.Core.ModManagement;
using Trainer.Native.Interop;

namespace Trainer.Games.BloodDungeon;

public static class Program
{
    public const string GameId = "BloodDungeon";

    [STAThread]
    public static void Main(string[] arguments)
    {
        // The copy that watches over the trainer needs no window, so it never loads the interface.
        if (RestoreGuard.Run(arguments, GameId, new NativeGameMemoryFactory())) return;
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
