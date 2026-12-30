using System.Runtime.InteropServices;
using Trainer.Core.Configuration;
using Trainer.Core.ModManagement;
using Trainer.Native.Interop;

namespace Trainer.Tests;

/// <summary>What used to travel next to the trainer, or inside a much larger one.</summary>
public sealed class SingleFileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "trainer-tests-" + Guid.NewGuid().ToString("N"));
    private string Native => NativeLibraryFile.PathOf(NativeLibraryFile.Read(), _root);

    [Fact]
    public void The_native_core_is_written_once_and_loaded()
    {
        NativeLibraryFile.Load(_root);
        Assert.Equal(NativeLibraryFile.Read(), File.ReadAllBytes(Native));
        var written = File.GetLastWriteTimeUtc(Native);
        NativeLibraryFile.Load(_root);
        Assert.Equal(written, File.GetLastWriteTimeUtc(Native));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(Native)!));
    }

    /// <summary>The refusal comes from the native core, so it was found and called.</summary>
    [Fact]
    public void The_native_core_answers()
    {
        var refusal = Assert.Throws<NotSupportedException>(() => NativeGameMemory.Open(Environment.ProcessId));
        Assert.StartsWith("Native open:", refusal.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void A_native_core_that_was_changed_is_replaced_before_loading(int kept)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Native)!);
        File.WriteAllBytes(Native, [.. NativeLibraryFile.Read().Take(kept)]);
        NativeLibraryFile.Load(_root);
        Assert.Equal(NativeLibraryFile.Read(), File.ReadAllBytes(Native));
    }

    [Fact]
    public void A_different_native_core_that_cannot_be_replaced_is_not_loaded()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Native)!);
        File.WriteAllBytes(Native, [1, 2, 3]);
        using (new FileStream(Native, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<IOException>(() => NativeLibraryFile.Load(_root));
    }

    [Fact]
    public void Both_licenses_are_written()
    {
        LicenseFiles.Write(_root, new NullLog());
        LicenseFiles.Write(_root, new NullLog());
        Assert.Contains("MIT License", File.ReadAllText(Path.Combine(_root, "licenses", "LICENSE.txt")));
        Assert.Contains("SIL OPEN FONT LICENSE", File.ReadAllText(Path.Combine(_root, "licenses", "OFL.txt")));
    }

    /// <summary>Files written by the earlier trainer, which used another JSON component.</summary>
    [Fact]
    public void Files_of_the_earlier_trainer_are_still_read()
    {
        Directory.CreateDirectory(Path.Combine(_root, "games"));
        File.WriteAllText(Path.Combine(_root, "settings.json"), "{\n  \"Language\": \"pt-BR\"\n}");
        File.WriteAllText(Path.Combine(_root, "games", "X.json"), "{\n  \"WindowLeft\": 12.5,\n  \"WindowTop\": null\n}");
        File.WriteAllText(Path.Combine(_root, "games", "X.restore.json"),
            """{"ProcessId": 7, "StartedAt": 639000000000000001, "Values": {"@gamespeed": {"Original": 60, "Written": 120.5, "Spent": false, "Before": null}, "Player.x": {"Original": 0, "Written": 99, "Spent": true, "Before": 5}}}""");
        var store = new SettingsStore(_root, new NullLog());
        Assert.Equal("pt-BR", store.Load<GlobalSettings>("settings").Language);
        var game = store.Load<GameSettings>("games/X");
        Assert.Equal((12.5, null), (game.WindowLeft, game.WindowTop));
        Check(store.Load<RestoreNote>("games/X.restore"));
        store.Save("games/X.restore", store.Load<RestoreNote>("games/X.restore"));
        Check(store.Load<RestoreNote>("games/X.restore"));

        static void Check(RestoreNote note)
        {
            Assert.Equal((7, 639000000000000001), (note.ProcessId, note.StartedAt));
            Assert.Equal(new HeldValue(60, 120.5), note.Values!["@gamespeed"]);
            Assert.Equal(new HeldValue(0, 99, true, 5), note.Values["Player.x"]);
        }
    }

    [Fact]
    public void The_trainer_needs_only_what_windows_already_has()
    {
        var trainer = typeof(NativeLibraryFile).Assembly;
        Assert.InRange(new FileInfo(trainer.Location).Length, 1, 5_000_000);
        Assert.All(trainer.GetReferencedAssemblies(), name => Assert.True(System.Reflection.Assembly.Load(name).GlobalAssemblyCache, name.Name));
    }

    public void Dispose()
    {
        // The loaded core stays in use until the tests end; Windows clears the temporary folder.
        try { Directory.Delete(_root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or DirectoryNotFoundException) { }
    }
}
