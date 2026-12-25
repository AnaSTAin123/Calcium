using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Calcium.Models;

public enum TweakKind { Tweak, Debloat }

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

public class TweakItem : Observable
{
    private bool _isApplied, _desired, _isScanned, _isExpanded, _isDrifted;
    private string _runState = "Pending";
    private string _runResult = "";

    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("risk")] public string Risk { get; set; } = "Safe";
    [JsonPropertyName("requiresAdmin")] public bool RequiresAdmin { get; set; }
    [JsonPropertyName("warning")] public string? Warning { get; set; }
    [JsonPropertyName("checkCommand")] public string CheckCommand { get; set; } = "";
    [JsonPropertyName("applyCommand")] public string ApplyCommand { get; set; } = "";
    [JsonPropertyName("revertCommand")] public string RevertCommand { get; set; } = "";

    [JsonIgnore] public TweakKind Kind { get; set; }
    [JsonIgnore] public string Group => Kind == TweakKind.Debloat ? "Apps" : Category;
    [JsonIgnore] public bool HasWarning => !string.IsNullOrWhiteSpace(Warning);

    /// <summary>Current real (or simulated) state on this machine.</summary>
    [JsonIgnore]
    public bool IsApplied
    {
        get => _isApplied;
        set { if (Set(ref _isApplied, value)) NotifyDerived(); }
    }

    /// <summary>State the user wants after Apply.</summary>
    [JsonIgnore]
    public bool Desired
    {
        get => _desired;
        set { if (Set(ref _desired, value)) NotifyDerived(); }
    }

    [JsonIgnore]
    public bool IsScanned
    {
        get => _isScanned;
        set { if (Set(ref _isScanned, value)) NotifyDerived(); }
    }

    [JsonIgnore] public bool IsExpanded { get => _isExpanded; set => Set(ref _isExpanded, value); }
    [JsonIgnore] public bool IsDrifted { get => _isDrifted; set => Set(ref _isDrifted, value); }
    [JsonIgnore] public string RunState { get => _runState; set => Set(ref _runState, value); }
    [JsonIgnore] public string RunResult { get => _runResult; set => Set(ref _runResult, value); }

    [JsonIgnore] public bool IsChange => IsScanned && Desired != IsApplied;

    [JsonIgnore]
    public string CurrentLabel => !IsScanned ? "Not scanned"
        : Kind == TweakKind.Debloat ? (IsApplied ? "Removed" : "Installed")
        : (IsApplied ? "Active" : "Default");

    [JsonIgnore]
    public string ActionLabel => Kind == TweakKind.Debloat
        ? (Desired ? "Remove" : "Restore")
        : (Desired ? "Apply" : "Revert");

    private void NotifyDerived()
    {
        OnPropertyChanged(nameof(IsChange));
        OnPropertyChanged(nameof(CurrentLabel));
        OnPropertyChanged(nameof(ActionLabel));
    }
}

public class PresetItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("accent")] public string Accent { get; set; } = "#4E7D67";
    [JsonPropertyName("itemIds")] public List<string> ItemIds { get; set; } = new();

    [JsonIgnore] public bool IsCustom { get; set; }
    [JsonIgnore] public string CountLabel => IsCustom ? "Pick items yourself" : $"{ItemIds.Count} items";
}

public class AppPackageItem : Observable
{
    private bool _isSelected;
    private bool _isInstalled;
    private string _status = "";

    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";

    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (IsInstalled && value) return; // Block selecting already-installed apps
            Set(ref _isSelected, value);
        }
    }

    [JsonIgnore]
    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (Set(ref _isInstalled, value))
            {
                if (value && _isSelected)
                {
                    _isSelected = false;
                    OnPropertyChanged(nameof(IsSelected));
                }
                OnPropertyChanged(nameof(CanInstall));
            }
        }
    }

    [JsonIgnore] public bool CanInstall => !IsInstalled;
    [JsonIgnore] public string Status { get => _status; set { if (Set(ref _status, value)) OnPropertyChanged(nameof(HasStatus)); } }
    [JsonIgnore] public bool HasStatus => !string.IsNullOrWhiteSpace(Status);
}

public class StartupEntry : Observable
{
    private bool _isEnabled;
    private string _status = "";

    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Location { get; set; } = ""; // "HKCU", "HKLM", "HKLM32", "Startup Folder"
    public string Impact { get; set; } = "Low"; // "High", "Medium", "Low"
    public bool RequiresAdmin { get; set; }

    public bool IsEnabled { get => _isEnabled; set => Set(ref _isEnabled, value); }
    public string Status { get => _status; set { if (Set(ref _status, value)) OnPropertyChanged(nameof(HasStatus)); } }
    public bool HasStatus => !string.IsNullOrWhiteSpace(Status);
}

public class ScheduledTaskItem : Observable
{
    private bool _isEnabled;
    private bool _isFound = true;
    private bool _isBusy;
    private string _stateLabel = "Not scanned";
    private string _status = "";

    [JsonPropertyName("taskPath")] public string TaskPath { get; set; } = "";
    [JsonPropertyName("taskName")] public string TaskName { get; set; } = "";
    [JsonPropertyName("displayName")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "Telemetry";
    [JsonPropertyName("impact")] public string Impact { get; set; } = "Low";
    [JsonPropertyName("description")] public string Description { get; set; } = "";

    [JsonIgnore] public string FullPath => $"{TaskPath}{TaskName}";
    [JsonIgnore] public bool IsEnabled { get => _isEnabled; set => Set(ref _isEnabled, value); }
    [JsonIgnore] public bool IsFound { get => _isFound; set => Set(ref _isFound, value); }
    [JsonIgnore] public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value); }
    [JsonIgnore] public string StateLabel { get => _stateLabel; set => Set(ref _stateLabel, value); }
    [JsonIgnore] public string Status { get => _status; set { if (Set(ref _status, value)) OnPropertyChanged(nameof(HasStatus)); } }
    [JsonIgnore] public bool HasStatus => !string.IsNullOrWhiteSpace(Status);
}

public class InstalledAppEntry : Observable
{
    private bool _isBusy;
    private string _status = "";

    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Version { get; set; } = "";
    public long SizeKb { get; set; }
    public string UninstallCommand { get; set; } = "";
    public string QuietUninstallCommand { get; set; } = "";
    public string Scope { get; set; } = "Machine"; // "User" | "Machine"
    public bool RequiresAdmin => Scope == "Machine";

    public string SizeLabel => SizeKb <= 0 ? ""
        : SizeKb >= 1024 * 1024 ? $"{SizeKb / (1024.0 * 1024.0):0.0} GB"
        : SizeKb >= 1024 ? $"{SizeKb / 1024.0:0} MB"
        : $"{SizeKb} KB";

    public string MetaLabel => string.Join(" · ",
        new[] { Publisher, Version, SizeLabel }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value); }
    public string Status { get => _status; set { if (Set(ref _status, value)) OnPropertyChanged(nameof(HasStatus)); } }
    public bool HasStatus => !string.IsNullOrWhiteSpace(Status);
}

public class SystemFixItem : Observable
{
    private bool _isRunning;
    private string _lastResult = "";

    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("requiresAdmin")] public bool RequiresAdmin { get; set; }
    [JsonPropertyName("timeoutSeconds")] public int TimeoutSeconds { get; set; } = 300;
    [JsonPropertyName("command")] public string Command { get; set; } = "";

    [JsonIgnore] public bool IsRunning { get => _isRunning; set => Set(ref _isRunning, value); }
    [JsonIgnore] public string LastResult { get => _lastResult; set { if (Set(ref _lastResult, value)) OnPropertyChanged(nameof(HasResult)); } }
    [JsonIgnore] public bool HasResult => !string.IsNullOrWhiteSpace(LastResult);
}

public class SnapshotRecord : Observable
{
    private bool _isBaseline;

    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; } = DateTime.Now;
    [JsonPropertyName("osBuild")] public string OsBuild { get; set; } = "";
    [JsonPropertyName("score")] public int Score { get; set; }
    [JsonPropertyName("isBaseline")] public bool IsBaseline { get => _isBaseline; set => Set(ref _isBaseline, value); }
    [JsonPropertyName("states")] public Dictionary<string, bool> States { get; set; } = new();

    [JsonIgnore] public string DateLabel => CreatedAt.ToString("d MMM yyyy · HH:mm");
    [JsonIgnore] public string SummaryLabel => $"{States.Count(kv => kv.Value)} active · {Score}% score · {OsBuild}";
}

public class DriftEntry
{
    public TweakItem Item { get; init; } = null!;
    public bool BaselineApplied { get; init; }
    public bool CurrentApplied { get; init; }

    public string ExpectedLabel => Item.Kind == TweakKind.Debloat
        ? (BaselineApplied ? "Removed" : "Installed")
        : (BaselineApplied ? "Active" : "Default");

    public string ActualLabel => Item.Kind == TweakKind.Debloat
        ? (CurrentApplied ? "Removed" : "Installed")
        : (CurrentApplied ? "Active" : "Default");

    public string Summary => Item.Kind == TweakKind.Debloat
        ? (BaselineApplied ? "Re-appeared on system (was removed in baseline)" : "Removed since baseline")
        : (BaselineApplied ? "Reset to Default (likely by Windows Update)" : "Enabled since baseline");
}

public class DnsBenchmarkResult : Observable
{
    private double? _latencyMs;
    private bool _isFastest;
    private double _barRatio;
    private string _status = "";

    public string Preset { get; set; } = "";
    public string PrimaryIp { get; set; } = "";
    public string SecondaryIp { get; set; } = "";

    public double? LatencyMs
    {
        get => _latencyMs;
        set
        {
            if (Set(ref _latencyMs, value))
            {
                OnPropertyChanged(nameof(LatencyLabel));
                OnPropertyChanged(nameof(IsReachable));
            }
        }
    }

    public bool IsFastest { get => _isFastest; set => Set(ref _isFastest, value); }
    public double BarRatio { get => _barRatio; set => Set(ref _barRatio, value); }
    public string Status { get => _status; set => Set(ref _status, value); }

    public bool IsReachable => LatencyMs.HasValue;
    public string LatencyLabel => LatencyMs.HasValue ? $"{LatencyMs.Value:0.0} ms" : "Timeout";
}

public class SystemSnapshot
{
    public string OsName { get; set; } = "Windows";
    public string OsBuild { get; set; } = "";
    public string MachineName { get; set; } = "";
    public string CpuName { get; set; } = "";
    public string RamTotal { get; set; } = "";
    public string SystemDriveFree { get; set; } = "";
    public bool IsAdmin { get; set; }
}

public class RollbackChange
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("appliedDesired")] public bool AppliedDesired { get; set; }
    [JsonPropertyName("revertCommand")] public string RevertCommand { get; set; } = "";
    [JsonPropertyName("requiresAdmin")] public bool RequiresAdmin { get; set; }
}

public class RollbackSession : Observable
{
    private bool _isRolledBack;

    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; } = DateTime.Now;
    [JsonPropertyName("changes")] public List<RollbackChange> Changes { get; set; } = new();
    [JsonPropertyName("isRolledBack")] public bool IsRolledBack { get => _isRolledBack; set => Set(ref _isRolledBack, value); }

    [JsonIgnore] public string DateLabel => CreatedAt.ToString("d MMM yyyy · HH:mm");
    [JsonIgnore] public string SummaryLabel => $"{Changes.Count} change{(Changes.Count == 1 ? "" : "s")}" + (IsRolledBack ? " · Rolled back" : "");
}

public class ActivityEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Level { get; set; } = "Info"; // Info, Success, DryRun, Error
    public string TimeLabel => Timestamp.ToString("HH:mm:ss");
}
