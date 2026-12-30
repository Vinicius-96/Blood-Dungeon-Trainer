using Trainer.Core.Logging;

namespace Trainer.Core.Configuration;

/// <summary>
/// The trainer is sent as a single file, so the licenses travel inside it. They are written to
/// <c>licenses</c> in the folder of the trainer, where anybody can read them.
/// </summary>
public static class LicenseFiles
{
    private const string Prefix = "Licenses.";

    public static void Write(string root, ILog log)
    {
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "licenses")).FullName;
            var assembly = typeof(LicenseFiles).Assembly;
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                using var text = new MemoryStream();
                stream.CopyTo(text);
                var path = Path.Combine(folder, name.Substring(Prefix.Length));
                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(text.ToArray())) File.WriteAllBytes(path, text.ToArray());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warn("App", "Could not write the licenses", e);
        }
    }
}
