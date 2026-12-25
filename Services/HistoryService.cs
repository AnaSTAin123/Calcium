using System.IO;
using System.Text.Json;
using Calcium.Models;

namespace Calcium.Services;

/// <summary>
/// Persists live Apply sessions to %LocalAppData%\Calcium\history.json
/// so users can roll back changes even after closing Calcium or restarting Windows.
/// </summary>
public class HistoryService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;

    public HistoryService()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Calcium");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "history.json");
    }

    public List<RollbackSession> Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return new List<RollbackSession>();
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<List<RollbackSession>>(json, JsonOptions) ?? new List<RollbackSession>();
        }
        catch
        {
            return new List<RollbackSession>();
        }
    }

    public void SaveAll(IEnumerable<RollbackSession> sessions)
    {
        try
        {
            var json = JsonSerializer.Serialize(sessions.Take(50), JsonOptions);
            File.WriteAllText(_filePath, json);
        }
        catch { }
    }
}
