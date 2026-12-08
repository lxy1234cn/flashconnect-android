using System.Text.Json;
using FlashConnect.Models;

namespace FlashConnect.Services;

public class WireGuardConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private string FilePath =>
        Path.Combine(FileSystem.AppDataDirectory, "wg_configs.json");

    public async Task<List<WireGuardConfig>> LoadAllAsync()
    {
        if (!File.Exists(FilePath))
            return new();
        var json = await File.ReadAllTextAsync(FilePath);
        return JsonSerializer.Deserialize<List<WireGuardConfig>>(json) ?? new();
    }

    public async Task SaveAllAsync(List<WireGuardConfig> configs)
    {
        var json = JsonSerializer.Serialize(configs, JsonOptions);
        await File.WriteAllTextAsync(FilePath, json);
    }

    public async Task AddAsync(WireGuardConfig config)
    {
        var configs = await LoadAllAsync();
        configs.Add(config);
        await SaveAllAsync(configs);
    }

    public async Task DeleteAsync(string id)
    {
        var configs = await LoadAllAsync();
        configs.RemoveAll(c => c.Id == id);
        await SaveAllAsync(configs);
    }

    public async Task UpdateAsync(WireGuardConfig updated)
    {
        var configs = await LoadAllAsync();
        var idx = configs.FindIndex(c => c.Id == updated.Id);
        if (idx >= 0)
        {
            configs[idx] = updated;
            await SaveAllAsync(configs);
        }
    }
}
