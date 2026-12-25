using System.IO;
using System.Text.Json;
using Calcium.Models;

namespace Calcium.Services;

/// <summary>
/// Persists named Windows state snapshots to %LocalAppData%\Calcium\snapshots.json
/// and computes Drift Guard diffs against the user's active baseline.
/// </summary>
public class SnapshotService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;

    public SnapshotService()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Calcium");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "snapshots.json");
    }

    public List<SnapshotRecord> Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return new List<SnapshotRecord>();
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<List<SnapshotRecord>>(json, JsonOptions) ?? new List<SnapshotRecord>();
        }
        catch
        {
            return new List<SnapshotRecord>();
        }
    }

    public void SaveAll(IEnumerable<SnapshotRecord> snapshots)
    {
        try
        {
            var json = JsonSerializer.Serialize(snapshots, JsonOptions);
            File.WriteAllText(_filePath, json);
        }
        catch { }
    }

    public SnapshotRecord CreateFromState(string name, string osBuild, int score, IEnumerable<TweakItem> items, bool isBaseline)
    {
        return new SnapshotRecord
        {
            Name = string.IsNullOrWhiteSpace(name) ? $"Snapshot {DateTime.Now:d MMM HH:mm}" : name.Trim(),
            CreatedAt = DateTime.Now,
            OsBuild = osBuild,
            Score = score,
            IsBaseline = isBaseline,
            States = items.ToDictionary(i => i.Id, i => i.IsApplied)
        };
    }

    public List<DriftEntry> ComputeDrift(SnapshotRecord? baseline, IEnumerable<TweakItem> currentItems)
    {
        var result = new List<DriftEntry>();
        foreach (var item in currentItems)
        {
            item.IsDrifted = false;
            if (baseline == null || !item.IsScanned) continue;
            if (!baseline.States.TryGetValue(item.Id, out var expected)) continue;

            if (item.IsApplied != expected)
            {
                item.IsDrifted = true;
                result.Add(new DriftEntry
                {
                    Item = item,
                    BaselineApplied = expected,
                    CurrentApplied = item.IsApplied
                });
            }
        }
        return result;
    }
}
