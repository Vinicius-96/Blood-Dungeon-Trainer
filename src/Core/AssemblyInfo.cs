using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: InternalsVisibleTo("Trainer.Tests.Unit")]
[assembly: InternalsVisibleTo("Trainer.Tests.Integration")]
[assembly: InternalsVisibleTo("Trainer.Tests.VisualRegression")]
// Windows components come only from Windows, never from the folder where the trainer happens to be.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
