using AudioBack.Core;

namespace AudioBack.App.Services;

/// <summary>Small local diagnostic log. It never contains audio.</summary>
internal static class Log
{
    private const long MaxBytes = 256 * 1024;

    public static void Write(object message)
    {
        try
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name);
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "log.txt");
            if (File.Exists(path) && new FileInfo(path).Length > MaxBytes) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:s} {message}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
