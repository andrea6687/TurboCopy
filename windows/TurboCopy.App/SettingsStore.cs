using System.IO;
using System.Text.Json;

namespace TurboCopy.App;

internal static class SettingsStore
{
    private static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TurboCopy", "settings.json");

    public static string? LoadLastSource()
    {
        try
        {
            if (!File.Exists(FilePath))
                return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
            if (doc.RootElement.TryGetProperty("ultimaSorgente", out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString();
        }
        catch (Exception)
        {
        }
        return null;
    }

    public static void SaveLastSource(string path)
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(new Dictionary<string, string> { ["ultimaSorgente"] = path });
        File.WriteAllText(FilePath, json);
    }
}
