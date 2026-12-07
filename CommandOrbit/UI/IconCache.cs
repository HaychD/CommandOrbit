using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommandOrbit.Core;

namespace CommandOrbit.UI;

internal static class IconCache
{
    private const int MaxEntries = 128;
    private static readonly Dictionary<string, (DateTime Stamp, ImageSource Image)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Load(string? path)
    {
        if(string.IsNullOrEmpty(path) || !File.Exists(path)) return null;

        try
        {
            var stamp = File.GetLastWriteTimeUtc(path);

            if(Cache.TryGetValue(path, out var hit) && hit.Stamp == stamp) return hit.Image;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = 64;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();

            if(Cache.Count >= MaxEntries) Cache.Clear();

            Cache[path] = (stamp, bmp);
            return bmp;
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, $"Icon load failed: {path}");
            return null;
        }
    }
}
