using System.IO;
using System.Text.Json;
using Calcium.Models;

namespace Calcium.Services;

public class CatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private readonly string _dataDir;

    public CatalogService()
    {
        _dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
    }

    public List<TweakItem> LoadTweaks()
    {
        var items = LoadList<TweakItem>("tweaks.json");
        foreach (var item in items) item.Kind = TweakKind.Tweak;
        return items;
    }

    public List<TweakItem> LoadBloatware()
    {
        var items = LoadList<TweakItem>("bloatware.json");
        foreach (var item in items) item.Kind = TweakKind.Debloat;
        return items;
    }

    public List<PresetItem> LoadPresets()
        => LoadList<PresetItem>("presets.json");

    public List<AppPackageItem> LoadApps()
        => LoadList<AppPackageItem>("apps.json");

    public List<SystemFixItem> LoadFixes()
        => LoadList<SystemFixItem>("fixes.json");

    public List<ScheduledTaskItem> LoadScheduledTasks()
        => LoadList<ScheduledTaskItem>("tasks.json");

    private List<T> LoadList<T>(string fileName)
    {
        var path = Path.Combine(_dataDir, fileName);
        if (!File.Exists(path)) return new List<T>();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? new List<T>();
    }
}
