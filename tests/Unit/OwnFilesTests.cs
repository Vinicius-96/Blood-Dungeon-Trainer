using Trainer.Core.Configuration;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.Tests;

/// <summary>The files that the trainer keeps, and the second copy of itself that it starts.</summary>
public sealed class OwnFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "trainer-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Two trainers in one folder would replace each other's license every time.</summary>
    [Fact]
    public void Every_trainer_has_a_folder_of_its_own() =>
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blood Dungeon Trainer"), SettingsStore.DefaultRoot);

    [Fact]
    public void A_license_changed_without_changing_its_size_is_written_again()
    {
        LicenseFiles.Write(_root, new NullLog());
        var path = Path.Combine(_root, "licenses", "LICENSE.txt");
        var original = File.ReadAllBytes(path);
        File.WriteAllBytes(path, new byte[original.Length]);
        LicenseFiles.Write(_root, new NullLog());
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    /// <summary>Anybody may use, change and pass the trainer on, as long as the author is credited.</summary>
    [Fact]
    public void The_license_is_free_and_credits_the_author()
    {
        LicenseFiles.Write(_root, new NullLog());
        var license = File.ReadAllText(Path.Combine(_root, "licenses", "LICENSE.txt"));
        Assert.StartsWith("MIT License", license);
        Assert.Contains("Copyright (c) 2026 Vinicius", license);
        Assert.Contains("The above copyright notice and this permission notice shall be included in all", license);
        var copyright = typeof(LicenseFiles).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyCopyrightAttribute), false).Cast<System.Reflection.AssemblyCopyrightAttribute>().Single().Copyright;
        Assert.Contains("Vinicius", copyright);
        Assert.Contains("MIT", copyright);
    }

    [Theory]
    [InlineData("x", "y")]
    [InlineData("99999999999999", "1")]
    [InlineData("1", "")]
    public void A_guard_started_with_wrong_arguments_ends_quietly(string id, string started) =>
        Assert.True(RestoreGuard.Run(["--guard", id, started], "Test", new NoGame()));

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    private sealed class NoGame : IGameMemoryFactory
    {
        public IGameMemory Open(int processId) => throw new NotSupportedException();
    }
}
