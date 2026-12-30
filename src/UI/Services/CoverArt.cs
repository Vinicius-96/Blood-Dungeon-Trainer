using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Trainer.Core.Logging;

namespace Trainer.UI.Services;

/// <summary>Reads the cover from this computer; the trainer carries no picture that belongs to the game.</summary>
public static class CoverArt
{
    public static ImageSource? Load(IEnumerable<string?> candidates, ILog log)
    {
        foreach (var path in candidates)
        {
            if (!File.Exists(path)) continue;
            try
            {
                using var stream = File.OpenRead(path);
                var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                image.Freeze();
                return image;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
            {
                log.Warn("Cover", "Could not read the picture", e);
            }
        }
        return null;
    }
}
