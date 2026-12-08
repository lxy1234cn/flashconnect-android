using System.Text.Json;
using FlashConnect.Models;

namespace FlashConnect.Services;

public class SettingsService
{
    private static readonly string FilePath = Path.Combine(FileSystem.AppDataDirectory, "settings.json");
    private AppSettings? _cached;

    public async Task<AppSettings> LoadAsync()
    {
        if (_cached != null)
            return _cached;

        if (!File.Exists(FilePath))
        {
            _cached = new AppSettings();
            return _cached;
        }

        try
        {
            var json = await File.ReadAllTextAsync(FilePath);
            _cached = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            _cached = new AppSettings();
        }

        return _cached;
    }

    public async Task SaveAsync(AppSettings settings)
    {
        _cached = settings;
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(FilePath, json);
    }
}
