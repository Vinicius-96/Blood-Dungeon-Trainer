using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using Trainer.Core.Logging;

namespace Trainer.Core.Configuration;

/// <summary>The same in every trainer.</summary>
public sealed class GlobalSettings
{
    public string? Language { get; set; }
}

/// <summary>Kept per game. Active mods are deliberately never stored.</summary>
public sealed class GameSettings
{
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
}

public sealed class SettingsStore(string root, ILog log)
{
    private static readonly DataContractJsonSerializerSettings Options = new() { UseSimpleDictionaryFormat = true };

    /// <summary>One folder per product (Directory.Build.props), so that two trainers never replace each other's files.</summary>
    public static string DefaultRoot { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        typeof(SettingsStore).Assembly.GetCustomAttribute<AssemblyProductAttribute>().Product);

    public T Load<T>(string name) where T : new()
    {
        try
        {
            var path = PathOf(name);
            if (!File.Exists(path)) return new T();
            T? value = default;
            Persist(() =>
            {
                // Another program may replace or delete the file meanwhile.
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                value = (T?)new DataContractJsonSerializer(typeof(T), Options).ReadObject(file);
            });
            return value ?? new T();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new T(); }
        catch (Exception e) when (e is IOException or SerializationException or XmlException or FormatException or UnauthorizedAccessException)
        {
            log.Warn("Settings", $"Could not read {name}; using defaults", e);
            return new T();
        }
    }

    public void Save<T>(string name, T value)
    {
        try
        {
            var path = PathOf(name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            using (var file = File.Create(temporary))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(file, new UTF8Encoding(false), false, true))
                new DataContractJsonSerializer(typeof(T), Options).WriteObject(writer, value);
            Persist(() => File.Move(temporary, path, true));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warn("Settings", $"Could not save {name}", e);
        }
    }

    public bool Exists(string name) => File.Exists(PathOf(name));

    public void Delete(string name)
    {
        try { if (File.Exists(PathOf(name))) Persist(() => File.Delete(PathOf(name))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warn("Settings", $"Could not delete {name}", e);
        }
    }

    /// <summary>Two programs share these files, so one may find a file busy for an instant.</summary>
    private static void Persist(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { action(); return; }
            catch (Exception e) when (attempt < 50 && e is (IOException or UnauthorizedAccessException) and not (FileNotFoundException or DirectoryNotFoundException)) { Thread.Sleep(1); }
        }
    }

    private string PathOf(string name) => Path.Combine(root, name + ".json");
}
