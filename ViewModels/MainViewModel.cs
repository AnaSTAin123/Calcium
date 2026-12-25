using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using Calcium.Models;
using Calcium.Services;
using Microsoft.Win32;

namespace Calcium.ViewModels;

public class MainViewModel : Observable
{
    private readonly CatalogService _catalog = new();
    private readonly PowerShellService _ps = new();
    private readonly SnapshotService _snapshots = new();
    private readonly HistoryService _history = new();

    private string _activeSection = "Refine"; // Refine | Apps | Tools | Drift | SetupXml
    private int _step = 1;
    private bool _isScanning, _hasScanned, _isApplying, _applyFinished, _isActivityOpen;
    private bool _createRestorePoint = true;
    private int _scanDone, _scoreBefore, _applyProgress;
    private string _filter = "All", _search = "";
    private string _statusMessage = "Ready — choose a profile or pick individual changes.";
    private string _applyTitle = "", _applySubtitle = "";
    private PresetItem? _selectedProfile;

    // Apps (winget + startup + installed + tasks)
    private string _appsTab = "Catalog"; // Catalog | Startup | Installed | Tasks
    private string _appFilter = "All", _appSearch = "";
    private string _startupSearch = "", _installedSearch = "", _tasksSearch = "";
    private bool _isAppBusy, _isTasksScanning, _hasScannedTasks, _hasCheckedWingetList;

    // Tools (Windows Update & DNS)
    private string _selectedUpdatePolicy = "Default";
    private string _selectedDns = "Auto";
    private bool _isToolBusy;
    private bool _isBenchmarkingDns;
    private string _fastestDnsName = "";

    // Drift Guard
    private string _newSnapshotName = "";

    public SystemSnapshot SystemInfo { get; }
    public List<TweakItem> AllItems { get; } = new();
    public ObservableCollection<TweakItem> VisibleItems { get; } = new();
    public ObservableCollection<TweakItem> ApplyItems { get; } = new();
    public ObservableCollection<PresetItem> Profiles { get; } = new();
    public ObservableCollection<ActivityEntry> ActivityLog { get; } = new();

    public List<AppPackageItem> AllApps { get; } = new();
    public ObservableCollection<AppPackageItem> VisibleApps { get; } = new();
    public List<StartupEntry> AllStartupItems { get; } = new();
    public ObservableCollection<StartupEntry> VisibleStartupItems { get; } = new();
    public List<InstalledAppEntry> AllInstalledApps { get; } = new();
    public ObservableCollection<InstalledAppEntry> VisibleInstalledApps { get; } = new();
    public List<ScheduledTaskItem> AllScheduledTasks { get; } = new();
    public ObservableCollection<ScheduledTaskItem> VisibleScheduledTasks { get; } = new();
    public ObservableCollection<SystemFixItem> SystemFixes { get; } = new();
    public ObservableCollection<DnsBenchmarkResult> DnsBenchmarks { get; } = new();
    public ObservableCollection<SnapshotRecord> Snapshots { get; } = new();
    public ObservableCollection<DriftEntry> DriftedItems { get; } = new();
    public ObservableCollection<RollbackSession> RollbackHistory { get; } = new();

    public MainViewModel()
    {
        SystemInfo = SystemInfoService.Collect();

        AllItems.AddRange(_catalog.LoadBloatware());
        AllItems.AddRange(_catalog.LoadTweaks());
        foreach (var item in AllItems)
            item.PropertyChanged += Item_PropertyChanged;

        foreach (var p in _catalog.LoadPresets()) Profiles.Add(p);
        Profiles.Add(new PresetItem
        {
            Id = "custom", Name = "Custom", IsCustom = true,
            Description = "Start from your current setup and hand-pick every change."
        });
        _selectedProfile = Profiles.FirstOrDefault();

        AllApps.AddRange(_catalog.LoadApps());
        foreach (var app in AllApps)
            app.PropertyChanged += App_PropertyChanged;

        foreach (var fix in _catalog.LoadFixes())
            SystemFixes.Add(fix);

        AllScheduledTasks.AddRange(_catalog.LoadScheduledTasks());
        RefreshVisibleTasks();

        foreach (var snap in _snapshots.Load().OrderByDescending(s => s.CreatedAt))
            Snapshots.Add(snap);

        foreach (var session in _history.Load().OrderByDescending(s => s.CreatedAt))
            RollbackHistory.Add(session);

        RefreshVisible();
        RefreshVisibleApps();
        RefreshStartupAndInstalled();
        Log("Ready", "Calcium 0.4", $"{AllItems.Count} tweaks, {AllApps.Count} catalog apps, {AllStartupItems.Count} startup items, {AllInstalledApps.Count} installed apps.", "Info");
    }

    // ── Top-level sections ─────────────────────────────────
    public string ActiveSection
    {
        get => _activeSection;
        set
        {
            if (!Set(ref _activeSection, value)) return;
            OnPropertyChanged(nameof(IsSectionRefine));
            OnPropertyChanged(nameof(IsSectionApps));
            OnPropertyChanged(nameof(IsSectionTools));
            OnPropertyChanged(nameof(IsSectionDrift));
            OnPropertyChanged(nameof(IsSectionSetupXml));
            if (value == "Apps" && !_hasCheckedWingetList)
                _ = VerifyCatalogInstalledViaWingetAsync();
        }
    }

    public bool IsSectionRefine => ActiveSection == "Refine";
    public bool IsSectionApps => ActiveSection == "Apps";
    public bool IsSectionTools => ActiveSection == "Tools";
    public bool IsSectionDrift => ActiveSection == "Drift";
    public bool IsSectionSetupXml => ActiveSection == "SetupXml";

    // ── Autounattend.xml Generator ─────────────────────────
    public AutounattendOptions Unattend { get; } = new();

    public bool UnattendBypassHardware
    {
        get => Unattend.BypassHardwareChecks;
        set { Unattend.BypassHardwareChecks = value; NotifyUnattend(); }
    }

    public bool UnattendBypassMsa
    {
        get => Unattend.BypassMicrosoftAccount;
        set { Unattend.BypassMicrosoftAccount = value; NotifyUnattend(); }
    }

    public bool UnattendCreateLocal
    {
        get => Unattend.CreateLocalAccount;
        set { Unattend.CreateLocalAccount = value; NotifyUnattend(); }
    }

    public string UnattendUsername
    {
        get => Unattend.LocalUsername;
        set { Unattend.LocalUsername = value; NotifyUnattend(); }
    }

    public string UnattendPassword
    {
        get => Unattend.LocalPassword;
        set { Unattend.LocalPassword = value; NotifyUnattend(); }
    }

    public bool UnattendAutoLogon
    {
        get => Unattend.AutoLogon;
        set { Unattend.AutoLogon = value; NotifyUnattend(); }
    }

    public bool UnattendSkipOobe
    {
        get => Unattend.SkipOobeScreens;
        set { Unattend.SkipOobeScreens = value; NotifyUnattend(); }
    }

    public bool UnattendDisableTelemetry
    {
        get => Unattend.DisableTelemetry;
        set { Unattend.DisableTelemetry = value; NotifyUnattend(); }
    }

    public bool UnattendDisableAi
    {
        get => Unattend.DisableAiFeatures;
        set { Unattend.DisableAiFeatures = value; NotifyUnattend(); }
    }

    public bool UnattendDisableBingAds
    {
        get => Unattend.DisableBingAndAds;
        set { Unattend.DisableBingAndAds = value; NotifyUnattend(); }
    }

    public bool UnattendShowExtensions
    {
        get => Unattend.ShowFileExtensions;
        set { Unattend.ShowFileExtensions = value; NotifyUnattend(); }
    }

    public bool UnattendClassicContext
    {
        get => Unattend.ClassicContextMenu;
        set { Unattend.ClassicContextMenu = value; NotifyUnattend(); }
    }

    public bool UnattendHideWidgets
    {
        get => Unattend.HideTaskbarWidgets;
        set { Unattend.HideTaskbarWidgets = value; NotifyUnattend(); }
    }

    public bool UnattendDisableMouseAccel
    {
        get => Unattend.DisableMouseAccel;
        set { Unattend.DisableMouseAccel = value; NotifyUnattend(); }
    }

    public string AutounattendXmlPreview => AutounattendService.Generate(Unattend);

    private void NotifyUnattend() => OnPropertyChanged(nameof(AutounattendXmlPreview));

    public void CopyAutounattendXml()
    {
        Clipboard.SetText(AutounattendXmlPreview);
        StatusMessage = "Copied autounattend.xml to clipboard.";
        Log("Setup XML", "Clipboard", "Copied generated autounattend.xml.", "Success");
    }

    public void ExportAutounattendXml()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Unattend XML (*.xml)|*.xml",
            FileName = "autounattend.xml"
        };
        if (dlg.ShowDialog() != true) return;

        File.WriteAllText(dlg.FileName, AutounattendXmlPreview);
        StatusMessage = $"Saved {Path.GetFileName(dlg.FileName)} — place it in the root of your Windows 11 USB installer.";
        Log("Setup XML", "Export", dlg.FileName, "Success");
    }

    // ── Flow / steps (within Refine) ───────────────────────
    public int Step
    {
        get => _step;
        set
        {
            if (!Set(ref _step, value)) return;
            OnPropertyChanged(nameof(IsStepScan));
            OnPropertyChanged(nameof(IsStepReview));
            OnPropertyChanged(nameof(IsStepApply));
            OnPropertyChanged(nameof(Step1State));
            OnPropertyChanged(nameof(Step2State));
            OnPropertyChanged(nameof(Step3State));
        }
    }

    public bool IsStepScan => Step == 1;
    public bool IsStepReview => Step == 2;
    public bool IsStepApply => Step == 3;
    public string Step1State => Step == 1 ? "Active" : (HasScanned ? "Done" : "Todo");
    public string Step2State => Step == 2 ? "Active" : (Step > 2 ? "Done" : "Todo");
    public string Step3State => Step == 3 ? (ApplyFinished ? "Done" : "Active") : "Todo";
    public bool CanNavigate => !IsApplying && !IsScanning;

    public bool IsActivityOpen { get => _isActivityOpen; set => Set(ref _isActivityOpen, value); }
    public string StatusMessage { get => _statusMessage; set => Set(ref _statusMessage, value); }

    // ── Scan ───────────────────────────────────────────────
    public bool IsScanning
    {
        get => _isScanning;
        set
        {
            if (!Set(ref _isScanning, value)) return;
            OnPropertyChanged(nameof(CanNavigate));
            NotifyHero();
        }
    }

    public bool HasScanned
    {
        get => _hasScanned;
        set
        {
            if (!Set(ref _hasScanned, value)) return;
            OnPropertyChanged(nameof(Step1State));
            NotifyHero();
        }
    }

    public int ScanDone { get => _scanDone; set { if (Set(ref _scanDone, value)) OnPropertyChanged(nameof(ScanLabel)); } }
    public string ScanLabel => $"{ScanDone} / {AllItems.Count}";

    public int AppliedCount => AllItems.Count(i => i.IsApplied);
    public int Score => AllItems.Count == 0 ? 0 : (int)Math.Round(AppliedCount * 100.0 / AllItems.Count);
    public int ScoreBefore { get => _scoreBefore; set => Set(ref _scoreBefore, value); }

    public string HeroTitle =>
        IsScanning ? "Looking around…" :
        !HasScanned ? "Let's take a look." :
        Score >= 80 ? "Beautifully refined." :
        Score >= 50 ? "Good, with room to refine." :
        "Plenty to tidy up.";

    public string HeroSubtitle =>
        IsScanning ? "Reading settings, services and installed apps. Nothing is being changed." :
        !HasScanned ? $"Calcium checks {AllItems.Count} settings, services and apps. Nothing changes until you approve it." :
        $"{AppliedCount} of {AllItems.Count} refinements are already in place. Choose a profile to build your plan.";

    // ── Profiles ───────────────────────────────────────────
    public PresetItem? SelectedProfile
    {
        get => _selectedProfile;
        set { if (Set(ref _selectedProfile, value)) ApplyProfileToPlan(); }
    }

    private void ApplyProfileToPlan()
    {
        if (SelectedProfile == null) return;
        var ids = new HashSet<string>(SelectedProfile.ItemIds, StringComparer.OrdinalIgnoreCase);
        foreach (var i in AllItems)
            i.Desired = i.IsApplied || (!SelectedProfile.IsCustom && ids.Contains(i.Id));
        NotifyPlan();
    }

    // ── Review / plan ──────────────────────────────────────
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) RefreshVisible(); } }
    public string Search { get => _search; set { if (Set(ref _search, value)) RefreshVisible(); } }

    public void RefreshVisible()
    {
        var q = Search.Trim();
        VisibleItems.Clear();
        foreach (var i in AllItems)
        {
            if (Filter != "All" && !string.Equals(i.Group, Filter, StringComparison.OrdinalIgnoreCase)) continue;
            if (q.Length > 0 &&
                !i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !i.Description.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            VisibleItems.Add(i);
        }
    }

    public void SelectAllVisible()
    {
        if (VisibleItems.Count == 0) return;
        foreach (var i in VisibleItems)
            i.Desired = true;
        NotifyPlan();
        StatusMessage = Filter == "All"
            ? $"Selected all {VisibleItems.Count} items."
            : $"Selected all {VisibleItems.Count} items in {Filter}.";
    }

    public void ClearVisibleChanges()
    {
        if (VisibleItems.Count == 0) return;
        foreach (var i in VisibleItems)
            i.Desired = i.IsApplied;
        NotifyPlan();
        StatusMessage = Filter == "All"
            ? "Cleared all pending changes."
            : $"Reset {Filter} items to their current state.";
    }

    public int PlanCount => AllItems.Count(i => i.IsChange);
    public int PlanForward => AllItems.Count(i => i.IsChange && i.Desired);
    public int PlanBack => AllItems.Count(i => i.IsChange && !i.Desired);
    public int PlanAdmin => AllItems.Count(i => i.IsChange && i.RequiresAdmin);
    public int PlanModerate => AllItems.Count(i => i.IsChange && i.Risk != "Safe");
    public bool HasPlan => PlanCount > 0;
    public bool PlanNeedsAdmin => PlanAdmin > 0 && !SystemInfo.IsAdmin;
    public int ProjectedScore => AllItems.Count == 0 ? 0 : (int)Math.Round(AllItems.Count(i => i.Desired) * 100.0 / AllItems.Count);
    public string ReviewButtonText => HasPlan ? $"Review {PlanCount} changes" : "Review plan";
    public string ApplyButtonText => $"Apply {PlanCount} changes";

    public bool CreateRestorePoint { get => _createRestorePoint; set => Set(ref _createRestorePoint, value); }

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TweakItem.Desired) or nameof(TweakItem.IsApplied))
            NotifyPlan();
    }

    // ── Apply ──────────────────────────────────────────────
    public bool IsApplying
    {
        get => _isApplying;
        set { if (Set(ref _isApplying, value)) OnPropertyChanged(nameof(CanNavigate)); }
    }

    public bool ApplyFinished
    {
        get => _applyFinished;
        set { if (Set(ref _applyFinished, value)) OnPropertyChanged(nameof(Step3State)); }
    }

    public int ApplyProgress { get => _applyProgress; set => Set(ref _applyProgress, value); }
    public string ApplyTitle { get => _applyTitle; set => Set(ref _applyTitle, value); }
    public string ApplySubtitle { get => _applySubtitle; set => Set(ref _applySubtitle, value); }

    // ── Apps (Winget + Startup + Installed) ────────────────
    public string AppsTab
    {
        get => _appsTab;
        set
        {
            if (!Set(ref _appsTab, value)) return;
            OnPropertyChanged(nameof(IsAppsTabCatalog));
            OnPropertyChanged(nameof(IsAppsTabStartup));
            OnPropertyChanged(nameof(IsAppsTabInstalled));
            OnPropertyChanged(nameof(IsAppsTabTasks));
            if (value == "Tasks" && !_hasScannedTasks)
                _ = ScanScheduledTasksAsync();
        }
    }

    public bool IsAppsTabCatalog => AppsTab == "Catalog";
    public bool IsAppsTabStartup => AppsTab == "Startup";
    public bool IsAppsTabInstalled => AppsTab == "Installed";
    public bool IsAppsTabTasks => AppsTab == "Tasks";

    public string AppFilter { get => _appFilter; set { if (Set(ref _appFilter, value)) RefreshVisibleApps(); } }
    public string AppSearch { get => _appSearch; set { if (Set(ref _appSearch, value)) RefreshVisibleApps(); } }
    public string StartupSearch { get => _startupSearch; set { if (Set(ref _startupSearch, value)) RefreshVisibleStartup(); } }
    public string InstalledSearch { get => _installedSearch; set { if (Set(ref _installedSearch, value)) RefreshVisibleInstalled(); } }
    public string TasksSearch { get => _tasksSearch; set { if (Set(ref _tasksSearch, value)) RefreshVisibleTasks(); } }
    public bool IsTasksScanning { get => _isTasksScanning; set => Set(ref _isTasksScanning, value); }
    public int StartupEnabledCount => AllStartupItems.Count(s => s.IsEnabled);
    public int StartupHighImpactCount => AllStartupItems.Count(s => s.IsEnabled && s.Impact == "High");
    public int InstalledAppsCount => AllInstalledApps.Count;
    public int ActiveTasksCount => AllScheduledTasks.Count(t => t.IsFound && t.IsEnabled);

    public void RefreshVisibleTasks()
    {
        var q = TasksSearch.Trim();
        VisibleScheduledTasks.Clear();
        foreach (var t in AllScheduledTasks)
        {
            if (q.Length > 0 &&
                !t.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !t.Description.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !t.Category.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            VisibleScheduledTasks.Add(t);
        }
    }

    public async Task ScanScheduledTasksAsync()
    {
        if (IsTasksScanning) return;
        IsTasksScanning = true;
        StatusMessage = "Scanning telemetry & bloat scheduled tasks…";

        var pairs = string.Join(",", AllScheduledTasks.Select(t =>
            $"@{{p='{t.TaskPath.Replace("'", "''")}';n='{t.TaskName.Replace("'", "''")}'}}"));
        var script = $"@({pairs}) | ForEach-Object {{ $t = Get-ScheduledTask -TaskPath $_.p -TaskName $_.n -ErrorAction SilentlyContinue; if ($t) {{ \"$($_.p)$($_.n)|$($t.State)\" }} else {{ \"$($_.p)$($_.n)|Missing\" }} }}";

        var res = await _ps.RunAsync(script, 30);
        if (res.Success && !string.IsNullOrWhiteSpace(res.Output))
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in res.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = line.LastIndexOf('|');
                if (idx > 0) map[line[..idx].Trim()] = line[(idx + 1)..].Trim();
            }

            foreach (var t in AllScheduledTasks)
            {
                if (map.TryGetValue(t.FullPath, out var state))
                {
                    if (state.Equals("Missing", StringComparison.OrdinalIgnoreCase))
                    {
                        t.IsFound = false;
                        t.IsEnabled = false;
                        t.StateLabel = "Not present";
                    }
                    else
                    {
                        t.IsFound = true;
                        t.IsEnabled = !state.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
                        t.StateLabel = state;
                    }
                }
            }
        }

        _hasScannedTasks = true;
        IsTasksScanning = false;
        OnPropertyChanged(nameof(ActiveTasksCount));
        StatusMessage = $"Scheduled tasks scanned — {ActiveTasksCount} active telemetry/bloat tasks.";
        Log("Tasks", "Scan", StatusMessage, "Success");
    }

    public async Task ToggleScheduledTaskAsync(ScheduledTaskItem task, bool desiredEnabled)
    {
        if (task.IsBusy) return;
        if (!task.IsFound)
        {
            task.Status = "Not on system";
            return;
        }

        task.IsBusy = true;
        var cmd = desiredEnabled
            ? $"Enable-ScheduledTask -TaskPath '{task.TaskPath}' -TaskName '{task.TaskName}'"
            : $"Disable-ScheduledTask -TaskPath '{task.TaskPath}' -TaskName '{task.TaskName}'";

        if (!SystemInfo.IsAdmin)
        {
            task.IsEnabled = !desiredEnabled;
            task.Status = "Needs admin";
            StatusMessage = "Modifying Windows scheduled tasks requires administrator rights.";
            Log("Tasks", task.DisplayName, "Requires administrator.", "Error");
        }
        else
        {
            var res = await _ps.RunAsync(cmd, 25);
            if (res.Success)
            {
                task.IsEnabled = desiredEnabled;
                task.StateLabel = desiredEnabled ? "Ready" : "Disabled";
                task.Status = desiredEnabled ? "Enabled" : "Disabled";
                StatusMessage = $"{task.DisplayName}: {(desiredEnabled ? "enabled" : "disabled")}.";
                Log("Tasks", task.DisplayName, task.Status, "Success");
            }
            else
            {
                task.IsEnabled = !desiredEnabled;
                task.Status = FirstLine(res.Error);
                StatusMessage = $"Failed to update '{task.DisplayName}': {task.Status}";
                Log("Tasks", task.DisplayName, res.Error, "Error");
            }
        }

        task.IsBusy = false;
        OnPropertyChanged(nameof(ActiveTasksCount));
    }

    public async Task DisableAllActiveTasksAsync()
    {
        var active = AllScheduledTasks.Where(t => t.IsFound && t.IsEnabled).ToList();
        if (active.Count == 0)
        {
            StatusMessage = "All detected telemetry & bloat tasks are already disabled.";
            return;
        }

        foreach (var task in active)
            await ToggleScheduledTaskAsync(task, desiredEnabled: false);
    }

    public void RefreshStartupAndInstalled()
    {
        AllStartupItems.Clear();
        AllStartupItems.AddRange(StartupAndAppsService.ScanStartupItems());
        RefreshVisibleStartup();

        AllInstalledApps.Clear();
        AllInstalledApps.AddRange(StartupAndAppsService.ScanInstalledApps());
        RefreshVisibleInstalled();

        MarkCatalogAppsFromRegistry();

        OnPropertyChanged(nameof(StartupEnabledCount));
        OnPropertyChanged(nameof(StartupHighImpactCount));
        OnPropertyChanged(nameof(InstalledAppsCount));
    }

    private void MarkCatalogAppsFromRegistry()
    {
        var installedNames = AllInstalledApps.Select(a => a.Name).ToList();
        foreach (var app in AllApps)
        {
            var matched = IsAppNameInstalled(app, installedNames);
            if (matched)
            {
                app.IsInstalled = true;
                if (string.IsNullOrWhiteSpace(app.Status))
                    app.Status = "Installed";
            }
        }
    }

    private static bool IsAppNameInstalled(AppPackageItem pkg, List<string> installedNames)
    {
        // Match full name or key token (e.g. "Brave Browser" -> "Brave", "7-Zip" -> "7-Zip", "OBS Studio" -> "OBS Studio")
        var candidates = new List<string> { pkg.Name };
        var idParts = pkg.Id.Split('.');
        if (idParts.Length >= 2 && idParts[^1].Length >= 4)
            candidates.Add(idParts[^1]);

        foreach (var c in candidates)
        {
            if (installedNames.Any(n =>
                n.Equals(c, StringComparison.OrdinalIgnoreCase) ||
                n.Contains(c, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        // Special friendly aliases for common apps whose DisplayName differs slightly from catalog name
        if (pkg.Id == "Brave.Brave" && installedNames.Any(n => n.Contains("Brave", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Mozilla.Firefox" && installedNames.Any(n => n.Contains("Firefox", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Google.Chrome" && installedNames.Any(n => n.Contains("Google Chrome", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Microsoft.VisualStudioCode" && installedNames.Any(n => n.Contains("Visual Studio Code", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Git.Git" && installedNames.Any(n => n.Equals("Git", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Git ", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "OpenJS.NodeJS.LTS" && installedNames.Any(n => n.Contains("Node.js", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Python.Python.3.12" && installedNames.Any(n => n.Contains("Python 3.12", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "VideoLAN.VLC" && installedNames.Any(n => n.Contains("VLC", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Valve.Steam" && installedNames.Any(n => n.Equals("Steam", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Steam", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Guru3D.Afterburner" && installedNames.Any(n => n.Contains("Afterburner", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "Telegram.TelegramDesktop" && installedNames.Any(n => n.Contains("Telegram", StringComparison.OrdinalIgnoreCase))) return true;
        if (pkg.Id == "voidtools.Everything" && installedNames.Any(n => n.Contains("Everything", StringComparison.OrdinalIgnoreCase))) return true;

        return false;
    }

    public async Task VerifyCatalogInstalledViaWingetAsync()
    {
        if (_hasCheckedWingetList) return;
        _hasCheckedWingetList = true;

        var res = await _ps.RunAsync("winget list --disable-interactivity", 30);
        if (!res.Success || string.IsNullOrWhiteSpace(res.Output)) return;

        var output = res.Output;
        int newlyFound = 0;
        foreach (var app in AllApps)
        {
            if (app.IsInstalled) continue;
            if (output.Contains(app.Id, StringComparison.OrdinalIgnoreCase))
            {
                app.IsInstalled = true;
                app.Status = "Installed";
                newlyFound++;
            }
        }

        if (newlyFound > 0)
            Log("Apps", "Catalog", $"Detected {newlyFound} additional installed app(s) via winget.", "Info");
    }

    public void RefreshVisibleStartup()
    {
        var q = StartupSearch.Trim();
        VisibleStartupItems.Clear();
        foreach (var s in AllStartupItems)
        {
            if (q.Length > 0 &&
                !s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !s.Command.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            VisibleStartupItems.Add(s);
        }
    }

    public void RefreshVisibleInstalled()
    {
        var q = InstalledSearch.Trim();
        VisibleInstalledApps.Clear();
        foreach (var a in AllInstalledApps)
        {
            if (q.Length > 0 &&
                !a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            VisibleInstalledApps.Add(a);
        }
    }

    public void ToggleStartupItem(StartupEntry entry, bool desiredEnabled)
    {
        if (entry.RequiresAdmin && !SystemInfo.IsAdmin)
        {
            entry.IsEnabled = !desiredEnabled;
            entry.Status = "Needs admin";
            StatusMessage = $"Changing '{entry.Name}' ({entry.Location}) requires administrator rights.";
            Log("Startup", entry.Name, "Requires administrator.", "Error");
        }
        else
        {
            var (ok, msg) = StartupAndAppsService.SetStartupEnabled(entry, desiredEnabled);
            if (ok)
            {
                entry.IsEnabled = desiredEnabled;
                entry.Status = desiredEnabled ? "Enabled" : "Disabled";
                StatusMessage = $"{entry.Name}: {msg}";
                Log("Startup", entry.Name, msg, "Success");
            }
            else
            {
                entry.IsEnabled = !desiredEnabled;
                entry.Status = msg;
                StatusMessage = $"Could not change '{entry.Name}': {msg}";
                Log("Startup", entry.Name, msg, "Error");
            }
        }

        OnPropertyChanged(nameof(StartupEnabledCount));
        OnPropertyChanged(nameof(StartupHighImpactCount));
    }

    public async Task UninstallInstalledAppAsync(InstalledAppEntry app)
    {
        if (app.IsBusy) return;
        var confirm = MessageBox.Show(
            $"Uninstall '{app.Name}' from your computer?",
            "Confirm Uninstall",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        app.IsBusy = true;
        app.Status = "Uninstalling…";
        StatusMessage = $"Uninstalling {app.Name}…";

        var (ok, msg) = await StartupAndAppsService.UninstallAppAsync(app);
        app.Status = msg;
        Log("Uninstall", app.Name, msg, ok ? "Success" : "Error");
        StatusMessage = ok ? $"Uninstalled {app.Name}." : $"{app.Name}: {msg}";
        if (ok)
        {
            AllInstalledApps.Remove(app);
            VisibleInstalledApps.Remove(app);
            OnPropertyChanged(nameof(InstalledAppsCount));
        }

        app.IsBusy = false;
    }
    public bool IsAppBusy { get => _isAppBusy; set => Set(ref _isAppBusy, value); }
    public int SelectedAppCount => AllApps.Count(a => a.IsSelected);
    public bool HasSelectedApps => SelectedAppCount > 0;
    public string InstallAppsButtonText => $"Install selected ({SelectedAppCount})";

    private void App_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppPackageItem.IsSelected))
        {
            OnPropertyChanged(nameof(SelectedAppCount));
            OnPropertyChanged(nameof(HasSelectedApps));
            OnPropertyChanged(nameof(InstallAppsButtonText));
        }
    }

    public void RefreshVisibleApps()
    {
        var q = AppSearch.Trim();
        VisibleApps.Clear();
        foreach (var app in AllApps)
        {
            if (AppFilter != "All" && !string.Equals(app.Category, AppFilter, StringComparison.OrdinalIgnoreCase)) continue;
            if (q.Length > 0 &&
                !app.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !app.Description.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !app.Id.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            VisibleApps.Add(app);
        }
    }

    public void SelectAllVisibleApps()
    {
        foreach (var app in VisibleApps.Where(a => !a.IsInstalled))
            app.IsSelected = true;
    }

    public void ClearSelectedApps()
    {
        foreach (var app in AllApps) app.IsSelected = false;
    }

    public async Task InstallSelectedAppsAsync()
    {
        var selected = AllApps.Where(a => a.IsSelected && !a.IsInstalled).ToList();
        if (selected.Count == 0 || IsAppBusy) return;

        IsAppBusy = true;
        int ok = 0, failed = 0;

        foreach (var app in selected)
        {
            app.Status = "Installing…";
            var cmd = $"winget install --id {app.Id} -e --silent --accept-package-agreements --accept-source-agreements";
            StatusMessage = $"Installing {app.Name}…";

            var res = await _ps.RunAsync(cmd, 300);
            if (res.Success)
            {
                app.IsInstalled = true;
                app.Status = "Installed";
                app.IsSelected = false;
                ok++;
                Log("Install", app.Name, "Installed via winget.", "Success");
            }
            else
            {
                app.Status = "Failed";
                failed++;
                Log("Install", app.Name, FirstLine(res.Error.Length > 0 ? res.Error : res.Output), "Error");
            }
        }

        IsAppBusy = false;
        StatusMessage = $"Finished apps: {ok} installed{(failed > 0 ? $", {failed} failed" : "")}.";
    }

    public async Task UninstallSelectedAppsAsync()
    {
        var selected = AllApps.Where(a => a.IsSelected).ToList();
        if (selected.Count == 0 || IsAppBusy) return;

        IsAppBusy = true;
        int ok = 0, failed = 0;

        foreach (var app in selected)
        {
            app.Status = "Uninstalling…";
            var cmd = $"winget uninstall --id {app.Id} -e --silent --accept-source-agreements";
            StatusMessage = $"Uninstalling {app.Name}…";

            var res = await _ps.RunAsync(cmd, 240);
            if (res.Success)
            {
                app.Status = "Removed";
                app.IsSelected = false;
                ok++;
                Log("Uninstall", app.Name, "Uninstalled via winget.", "Success");
            }
            else
            {
                app.Status = "Not found / Failed";
                failed++;
                Log("Uninstall", app.Name, FirstLine(res.Error.Length > 0 ? res.Error : res.Output), "Error");
            }
        }

        IsAppBusy = false;
        StatusMessage = $"Uninstall finished: {ok} removed{(failed > 0 ? $", {failed} failed" : "")}.";
    }

    public async Task UpgradeAllAppsAsync()
    {
        if (IsAppBusy) return;
        IsAppBusy = true;
        const string cmd = "winget upgrade --all --silent --accept-package-agreements --accept-source-agreements";
        StatusMessage = "Upgrading all installed winget packages…";

        var res = await _ps.RunAsync(cmd, 600);
        Log("Upgrade", "All Packages", res.Success ? "All packages up to date." : FirstLine(res.Error), res.Success ? "Success" : "Error");
        StatusMessage = res.Success ? "All winget packages upgraded." : $"Upgrade finished with issues: {FirstLine(res.Error)}";

        IsAppBusy = false;
    }

    // ── Updates, DNS & Fixes (Tools) ───────────────────────
    public string SelectedUpdatePolicy { get => _selectedUpdatePolicy; set => Set(ref _selectedUpdatePolicy, value); }
    public string SelectedDns { get => _selectedDns; set => Set(ref _selectedDns, value); }
    public bool IsToolBusy { get => _isToolBusy; set => Set(ref _isToolBusy, value); }
    public bool IsBenchmarkingDns { get => _isBenchmarkingDns; set => Set(ref _isBenchmarkingDns, value); }
    public bool HasDnsBenchmarks => DnsBenchmarks.Count > 0;
    public string FastestDnsName { get => _fastestDnsName; set { if (Set(ref _fastestDnsName, value)) { OnPropertyChanged(nameof(HasFastestDns)); OnPropertyChanged(nameof(ApplyFastestDnsLabel)); } } }
    public bool HasFastestDns => !string.IsNullOrEmpty(FastestDnsName);
    public string ApplyFastestDnsLabel => HasFastestDns ? $"Apply fastest ({FastestDnsName})" : "Apply fastest";

    public async Task BenchmarkDnsAsync()
    {
        if (IsBenchmarkingDns) return;
        IsBenchmarkingDns = true;
        FastestDnsName = "";
        StatusMessage = "Benchmarking DNS resolvers via UDP port 53…";

        var results = await DnsBenchmarkService.BenchmarkAsync();
        DnsBenchmarks.Clear();
        foreach (var r in results)
            DnsBenchmarks.Add(r);

        OnPropertyChanged(nameof(HasDnsBenchmarks));

        var fastest = results.FirstOrDefault(r => r.IsFastest);
        if (fastest != null)
        {
            FastestDnsName = fastest.Preset;
            StatusMessage = $"DNS benchmark complete — {fastest.Preset} ({fastest.PrimaryIp}) is fastest at {fastest.LatencyLabel}.";
            Log("DNS Bench", fastest.Preset, $"Fastest resolver: {fastest.PrimaryIp} ({fastest.LatencyLabel})", "Success");
        }
        else
        {
            StatusMessage = "DNS benchmark finished — no resolvers responded.";
            Log("DNS Bench", "Timeout", "Could not reach any DNS resolver on UDP 53.", "Error");
        }

        IsBenchmarkingDns = false;
    }

    public Task ApplyFastestDnsAsync()
        => HasFastestDns ? ApplyDnsAsync(FastestDnsName) : Task.CompletedTask;

    public async Task DetectCurrentToolsStateAsync()
    {
        // Detect real Windows Update policy from Registry & service state
        try
        {
            using var wuAu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU");
            using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
            if (wuAu?.GetValue("NoAutoUpdate") is int noAuto && noAuto == 1)
                SelectedUpdatePolicy = "Disabled";
            else if (wu?.GetValue("DeferFeatureUpdates") is int defer && defer == 1)
                SelectedUpdatePolicy = "Security";
            else
                SelectedUpdatePolicy = "Default";
        }
        catch { }

        // Detect real active IPv4 DNS resolver on up network adapters
        try
        {
            var res = await _ps.RunAsync(
                "$idx = (Get-NetAdapter | Where-Object Status -eq 'Up' | Select-Object -First 1).ifIndex; if ($idx) { (Get-DnsClientServerAddress -InterfaceIndex $idx -AddressFamily IPv4).ServerAddresses -join ',' }",
                15);
            if (res.Success && !string.IsNullOrWhiteSpace(res.Output))
            {
                var first = res.Output.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
                SelectedDns = first switch
                {
                    "1.1.1.1" or "1.0.0.1" => "Cloudflare",
                    "9.9.9.9" or "149.112.112.112" => "Quad9",
                    "8.8.8.8" or "8.8.4.4" => "Google",
                    "94.140.14.14" or "94.140.15.15" => "AdGuard",
                    "" => "Auto",
                    _ => first
                };
            }
        }
        catch { }
    }

    public async Task ApplyUpdatePolicyAsync(string policy)
    {
        if (IsToolBusy) return;
        if (policy == "Disabled")
        {
            var confirm = MessageBox.Show(
                "Disable Windows Update service (wuauserv) and automatic updates?\n\nSecurity updates will stop until you re-enable them.",
                "Confirm Disable Updates",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
        }
        SelectedUpdatePolicy = policy;
        IsToolBusy = true;

        string script = policy switch
        {
            "Security" => "$p='HKLM:\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate'; New-Item -Path $p -Force | Out-Null; Set-ItemProperty -Path $p -Name 'DeferFeatureUpdates' -Type DWord -Value 1; Set-ItemProperty -Path $p -Name 'DeferFeatureUpdatesPeriodInDays' -Type DWord -Value 365; Set-ItemProperty -Path $p -Name 'DeferQualityUpdates' -Type DWord -Value 1; Set-ItemProperty -Path $p -Name 'DeferQualityUpdatesPeriodInDays' -Type DWord -Value 4; Set-Service wuauserv -StartupType Manual -ErrorAction SilentlyContinue",
            "Disabled" => "$p='HKLM:\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU'; New-Item -Path $p -Force | Out-Null; Set-ItemProperty -Path $p -Name 'NoAutoUpdate' -Type DWord -Value 1; Stop-Service wuauserv -Force -ErrorAction SilentlyContinue; Set-Service wuauserv -StartupType Disabled",
            _ => "Remove-Item -Path 'HKLM:\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate' -Recurse -Force -ErrorAction SilentlyContinue; Set-Service wuauserv -StartupType Manual -ErrorAction SilentlyContinue"
        };

        if (!SystemInfo.IsAdmin)
        {
            Log("Updates", policy, "Requires administrator.", "Error");
            StatusMessage = "Windows Update policies require administrator rights.";
        }
        else
        {
            var res = await _ps.RunAsync(script);
            Log("Updates", policy, res.Success ? "Policy applied." : FirstLine(res.Error), res.Success ? "Success" : "Error");
            StatusMessage = res.Success ? $"Windows Update set to {policy}." : $"Failed: {FirstLine(res.Error)}";
        }

        IsToolBusy = false;
    }

    public async Task ApplyDnsAsync(string preset)
    {
        if (IsToolBusy) return;
        SelectedDns = preset;
        IsToolBusy = true;

        string script = preset switch
        {
            "Cloudflare" => "Get-NetAdapter | Where-Object Status -eq 'Up' | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('1.1.1.1','1.0.0.1') }; ipconfig /flushdns",
            "Quad9" => "Get-NetAdapter | Where-Object Status -eq 'Up' | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('9.9.9.9','149.112.112.112') }; ipconfig /flushdns",
            "Google" => "Get-NetAdapter | Where-Object Status -eq 'Up' | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('8.8.8.8','8.8.4.4') }; ipconfig /flushdns",
            "AdGuard" => "Get-NetAdapter | Where-Object Status -eq 'Up' | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('94.140.14.14','94.140.15.15') }; ipconfig /flushdns",
            _ => "Get-NetAdapter | Where-Object Status -eq 'Up' | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ResetServerAddresses }; ipconfig /flushdns"
        };

        if (!SystemInfo.IsAdmin)
        {
            Log("DNS", preset, "Requires administrator.", "Error");
            StatusMessage = "Changing DNS requires administrator rights.";
        }
        else
        {
            var res = await _ps.RunAsync(script);
            Log("DNS", preset, res.Success ? "DNS updated & flushed." : FirstLine(res.Error), res.Success ? "Success" : "Error");
            StatusMessage = res.Success ? $"DNS switched to {preset}." : $"Failed: {FirstLine(res.Error)}";
        }

        IsToolBusy = false;
    }

    public async Task RunFixAsync(SystemFixItem fix)
    {
        if (fix.IsRunning) return;
        fix.IsRunning = true;
        fix.LastResult = "Running…";
        StatusMessage = $"Running {fix.Name}…";

        if (fix.RequiresAdmin && !SystemInfo.IsAdmin)
        {
            fix.LastResult = "Needs admin";
            Log("Fix", fix.Name, "Requires administrator.", "Error");
            StatusMessage = $"{fix.Name} requires administrator rights.";
        }
        else
        {
            var timeout = fix.TimeoutSeconds > 0 ? fix.TimeoutSeconds : 300;
            var res = await _ps.RunAsync(fix.Command, timeout);
            var okMsg = !string.IsNullOrWhiteSpace(res.Output) ? FirstLine(res.Output) : "Completed";
            var errMsg = FirstLine(res.Error, res.Output);
            fix.LastResult = res.Success ? okMsg : errMsg;
            Log("Fix", fix.Name, res.Success ? okMsg : errMsg, res.Success ? "Success" : "Error");
            StatusMessage = res.Success ? $"{fix.Name}: {okMsg}." : $"{fix.Name} failed: {errMsg}";
        }

        fix.IsRunning = false;
    }

    // ── One-of-a-Kind: Update Drift Guard ──────────────────
    public string NewSnapshotName { get => _newSnapshotName; set => Set(ref _newSnapshotName, value); }
    public SnapshotRecord? ActiveBaseline => Snapshots.FirstOrDefault(s => s.IsBaseline);
    public bool HasBaseline => ActiveBaseline != null;
    public int DriftCount => DriftedItems.Count;
    public bool HasDrift => DriftCount > 0;

    public string DriftBadgeText => !HasBaseline ? "No baseline" : HasDrift ? $"{DriftCount} drifted" : "In sync";

    public string DriftHeroTitle =>
        !HasBaseline ? "Protect your setup from Windows Updates." :
        HasDrift ? $"{DriftCount} setting{(DriftCount == 1 ? "" : "s")} drifted from your baseline." :
        "Everything matches your baseline.";

    public string DriftHeroSubtitle =>
        !HasBaseline ? "Save a snapshot of your current Windows state as a Baseline. Whenever a Windows Update silently re-enables telemetry, Bing, or Copilot, Drift Guard catches it." :
        HasDrift ? $"Compared against '{ActiveBaseline!.Name}' ({ActiveBaseline.DateLabel}). Re-enforce with one click." :
        $"Baseline '{ActiveBaseline!.Name}' ({ActiveBaseline.DateLabel}) is 100% intact.";

    public void SaveSnapshot(bool asBaseline)
    {
        if (!HasScanned)
        {
            StatusMessage = "Run a scan first before saving a snapshot.";
            return;
        }

        if (asBaseline)
        {
            foreach (var s in Snapshots) s.IsBaseline = false;
        }

        var name = string.IsNullOrWhiteSpace(NewSnapshotName)
            ? (asBaseline ? $"Baseline {DateTime.Now:d MMM}" : $"Snapshot {DateTime.Now:d MMM HH:mm}")
            : NewSnapshotName.Trim();

        var snap = _snapshots.CreateFromState(name, SystemInfo.OsBuild, Score, AllItems, asBaseline || !HasBaseline);
        Snapshots.Insert(0, snap);
        _snapshots.SaveAll(Snapshots);
        NewSnapshotName = "";

        RefreshDrift();
        StatusMessage = $"Saved '{snap.Name}'{(snap.IsBaseline ? " as active baseline" : "")}.";
        Log("Drift Guard", snap.Name, snap.SummaryLabel, "Success");
    }

    public void SetAsBaseline(SnapshotRecord snap)
    {
        foreach (var s in Snapshots) s.IsBaseline = ReferenceEquals(s, snap);
        _snapshots.SaveAll(Snapshots);
        RefreshDrift();
        StatusMessage = $"Active baseline set to '{snap.Name}'.";
        Log("Drift Guard", "Baseline", $"Now tracking against '{snap.Name}'.", "Info");
    }

    public void DeleteSnapshot(SnapshotRecord snap)
    {
        Snapshots.Remove(snap);
        if (snap.IsBaseline && Snapshots.Count > 0)
            Snapshots[0].IsBaseline = true;
        _snapshots.SaveAll(Snapshots);
        RefreshDrift();
        StatusMessage = $"Deleted snapshot '{snap.Name}'.";
    }

    public void RefreshDrift()
    {
        DriftedItems.Clear();
        foreach (var d in _snapshots.ComputeDrift(ActiveBaseline, AllItems))
            DriftedItems.Add(d);

        OnPropertyChanged(nameof(ActiveBaseline));
        OnPropertyChanged(nameof(HasBaseline));
        OnPropertyChanged(nameof(DriftCount));
        OnPropertyChanged(nameof(HasDrift));
        OnPropertyChanged(nameof(DriftBadgeText));
        OnPropertyChanged(nameof(DriftHeroTitle));
        OnPropertyChanged(nameof(DriftHeroSubtitle));
    }

    public async Task ReenforceBaselineAsync()
    {
        if (!HasDrift || IsApplying) return;

        foreach (var item in AllItems)
            item.Desired = item.IsApplied;

        foreach (var drift in DriftedItems)
            drift.Item.Desired = drift.BaselineApplied;

        NotifyPlan();
        ActiveSection = "Refine";
        await ApplyPlanAsync();
    }

    // ── Core Refine Commands ───────────────────────────────
    public async Task ScanAsync()
    {
        if (IsScanning || IsApplying) return;
        IsScanning = true;
        ScanDone = 0;
        StatusMessage = "Scanning…";

        using var gate = new SemaphoreSlim(6);
        var tasks = AllItems.Select(async item =>
        {
            await gate.WaitAsync();
            try
            {
                item.IsApplied = await _ps.CheckBoolAsync(item.CheckCommand);
                item.IsScanned = true;
            }
            finally
            {
                gate.Release();
                ScanDone++;
            }
        });
        await Task.WhenAll(tasks);

        HasScanned = true;
        IsScanning = false;
        ApplyProfileToPlan();
        NotifyScore();
        RefreshDrift();
        _ = DetectCurrentToolsStateAsync();

        StatusMessage = HasDrift
            ? $"Scan complete — {DriftCount} setting{(DriftCount == 1 ? "" : "s")} drifted from your baseline!"
            : $"Scan complete — {AppliedCount} of {AllItems.Count} refinements in place.";
        Log("Scan", "System", StatusMessage, HasDrift ? "Error" : "Success");
    }

    public void GoToReview()
    {
        if (!HasScanned || !CanNavigate) return;
        ActiveSection = "Refine";
        Step = 2;
    }

    public void GoToScan()
    {
        if (!CanNavigate) return;
        ActiveSection = "Refine";
        if (Step == 3) { ApplyFinished = false; ApplyItems.Clear(); }
        Step = 1;
    }

    public async Task ApplyPlanAsync()
    {
        var plan = AllItems.Where(i => i.IsChange).ToList();
        if (plan.Count == 0 || IsApplying) return;

        var confirm = MessageBox.Show(
            $"Apply {plan.Count} change(s) to Windows?\n\nYou can roll them back anytime from the History panel.",
            "Confirm Changes",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        ScoreBefore = Score;
        Step = 3;
        await RunAsync(plan, withRestorePoint: CreateRestorePoint, isUndo: false);
    }

    public async Task UndoLastAsync()
    {
        var done = ApplyItems.Where(i => i.RunState == "Done").ToList();
        if (done.Count == 0 || IsApplying) return;

        foreach (var i in done) i.Desired = !i.Desired;
        ScoreBefore = Score;
        await RunAsync(done, withRestorePoint: false, isUndo: true);
    }

    private async Task RunAsync(List<TweakItem> plan, bool withRestorePoint, bool isUndo)
    {
        IsApplying = true;
        ApplyFinished = false;
        ApplyProgress = 0;
        ApplyItems.Clear();
        foreach (var i in plan) { i.RunState = "Pending"; i.RunResult = ""; ApplyItems.Add(i); }

        ApplyTitle = isUndo ? "Undoing changes…" : "Applying your plan…";
        ApplySubtitle = "Please keep Calcium open until it finishes.";

        if (withRestorePoint)
        {
            if (SystemInfo.IsAdmin)
            {
                StatusMessage = "Creating a restore point…";
                var rp = await _ps.CreateRestorePointAsync("Calcium");
                Log("Safety", "Restore point", rp.Success ? "Created." : rp.Error, rp.Success ? "Success" : "Error");
            }
            else
            {
                Log("Safety", "Restore point", "Skipped — requires administrator.", "Error");
            }
        }

        int ok = 0, failed = 0, n = 0;
        var sessionChanges = new List<RollbackChange>();
        foreach (var item in plan)
        {
            item.RunState = "Running";
            var target = item.Desired;
            var cmd = target ? item.ApplyCommand : item.RevertCommand;
            var undoCmd = target ? item.RevertCommand : item.ApplyCommand;
            StatusMessage = $"{item.ActionLabel}: {item.Name}";

            if (item.RequiresAdmin && !SystemInfo.IsAdmin)
            {
                item.Desired = item.IsApplied;
                item.RunState = "Failed";
                item.RunResult = "Needs administrator";
                failed++;
                Log(item.ActionLabel, item.Name, "Requires administrator.", "Error");
            }
            else
            {
                var res = await _ps.RunAsync(cmd);
                if (res.Success)
                {
                    item.IsApplied = target;
                    item.RunState = "Done";
                    item.RunResult = "Done";
                    ok++;
                    sessionChanges.Add(new RollbackChange
                    {
                        Id = item.Id,
                        Name = item.Name,
                        AppliedDesired = target,
                        RevertCommand = undoCmd,
                        RequiresAdmin = item.RequiresAdmin
                    });
                    Log(item.ActionLabel, item.Name, "Completed.", "Success");
                }
                else
                {
                    item.Desired = item.IsApplied;
                    item.RunState = "Failed";
                    item.RunResult = FirstLine(res.Error);
                    failed++;
                    Log(item.ActionLabel, item.Name, res.Error, "Error");
                }
            }

            n++;
            ApplyProgress = (int)Math.Round(n * 100.0 / plan.Count);
        }

        if (!isUndo && sessionChanges.Count > 0)
        {
            RollbackHistory.Insert(0, new RollbackSession
            {
                CreatedAt = DateTime.Now,
                Changes = sessionChanges
            });
            _history.SaveAll(RollbackHistory);
            OnPropertyChanged(nameof(HasRollbackHistory));
        }

        IsApplying = false;
        ApplyFinished = true;
        NotifyScore();
        RefreshDrift();

        ApplyTitle = failed == 0
            ? (isUndo ? "Changes undone." : "All done.")
            : $"Finished with {failed} issue{(failed == 1 ? "" : "s")}.";
        ApplySubtitle = $"{ok} changes completed{(failed > 0 ? $", {failed} could not be applied" : "")}. Every change can be undone.";
        StatusMessage = ApplySubtitle;
    }

    public bool HasRollbackHistory => RollbackHistory.Count > 0;

    public async Task RollbackSessionAsync(RollbackSession session)
    {
        if (IsApplying || session.IsRolledBack || session.Changes.Count == 0) return;

        var confirm = MessageBox.Show(
            $"Roll back {session.Changes.Count} change(s) from {session.DateLabel}?",
            "Confirm Rollback",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        IsApplying = true;
        int ok = 0, failed = 0;

        foreach (var ch in session.Changes)
        {
            if (ch.RequiresAdmin && !SystemInfo.IsAdmin)
            {
                failed++;
                Log("Rollback", ch.Name, "Requires administrator.", "Error");
            }
            else
            {
                var res = await _ps.RunAsync(ch.RevertCommand);
                if (res.Success)
                {
                    var match = AllItems.FirstOrDefault(i => i.Id == ch.Id);
                    if (match != null) { match.IsApplied = !ch.AppliedDesired; match.Desired = match.IsApplied; }
                    ok++;
                    Log("Rollback", ch.Name, "Reverted.", "Success");
                }
                else
                {
                    failed++;
                    Log("Rollback", ch.Name, FirstLine(res.Error), "Error");
                }
            }
        }

        if (failed == 0)
        {
            session.IsRolledBack = true;
            _history.SaveAll(RollbackHistory);
        }

        IsApplying = false;
        NotifyScore();
        RefreshDrift();
        StatusMessage = $"Rollback finished: {ok} reverted{(failed > 0 ? $", {failed} failed" : "")}.";
    }

    public void ExportPowerShellScript()
    {
        var changes = AllItems.Where(i => i.IsChange).ToList();
        var apps = AllApps.Where(a => a.IsSelected).ToList();
        if (changes.Count == 0 && apps.Count == 0)
        {
            StatusMessage = "Select at least one tweak or app to export as a PowerShell script.";
            return;
        }

        var dlg = new SaveFileDialog
        {
            Filter = "PowerShell script (*.ps1)|*.ps1",
            FileName = "calcium-setup.ps1"
        };
        if (dlg.ShowDialog() != true) return;

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("# Generated by Calcium — Windows Refinement Utility");
        sb.AppendLine($"# Date: {DateTime.Now:yyyy-MM-dd HH:mm} | Machine: {SystemInfo.MachineName}");
        sb.AppendLine("# Run from an elevated (Administrator) PowerShell prompt.");
        sb.AppendLine();
        sb.AppendLine("$ErrorActionPreference = 'Continue'");
        sb.AppendLine();

        if (changes.Count > 0)
        {
            sb.AppendLine("# ── Tweaks & Debloat ─────────────────────────────────────");
            foreach (var item in changes)
            {
                var cmd = item.Desired ? item.ApplyCommand : item.RevertCommand;
                sb.AppendLine($"Write-Host '[{item.ActionLabel}] {item.Name.Replace("'", "''")}' -ForegroundColor Cyan");
                sb.AppendLine(cmd);
                sb.AppendLine();
            }
        }

        if (apps.Count > 0)
        {
            sb.AppendLine("# ── Winget Apps ──────────────────────────────────────────");
            foreach (var app in apps)
            {
                sb.AppendLine($"Write-Host '[Install] {app.Name.Replace("'", "''")}' -ForegroundColor Green");
                sb.AppendLine($"winget install --id {app.Id} -e --silent --accept-package-agreements --accept-source-agreements");
                sb.AppendLine();
            }
        }

        sb.AppendLine("Write-Host 'Done! Calcium script completed.' -ForegroundColor Green");
        File.WriteAllText(dlg.FileName, sb.ToString());
        StatusMessage = $"Exported {Path.GetFileName(dlg.FileName)} ({changes.Count} tweaks, {apps.Count} apps).";
        Log("Export PS1", Path.GetFileName(dlg.FileName), StatusMessage, "Success");
    }

    public void ExportPlan()
    {
        var dlg = new SaveFileDialog { Filter = "Calcium profile (*.json)|*.json", FileName = "calcium-profile.json" };
        if (dlg.ShowDialog() != true) return;

        var preset = new PresetItem
        {
            Id = "user-" + DateTime.Now.ToString("yyyyMMddHHmm"),
            Name = Path.GetFileNameWithoutExtension(dlg.FileName),
            Description = $"Saved from {SystemInfo.MachineName} on {DateTime.Now:d MMM yyyy}.",
            ItemIds = AllItems.Where(i => i.Desired).Select(i => i.Id).ToList()
        };
        File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }));
        StatusMessage = $"Saved profile with {preset.ItemIds.Count} items.";
        Log("Export", preset.Name, StatusMessage, "Success");
    }

    public void ImportPlan()
    {
        var dlg = new OpenFileDialog { Filter = "Calcium profile (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var preset = JsonSerializer.Deserialize<PresetItem>(File.ReadAllText(dlg.FileName),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (preset == null || preset.ItemIds.Count == 0) { StatusMessage = "That file isn't a Calcium profile."; return; }
            Profiles.Insert(Profiles.Count - 1, preset);
            SelectedProfile = preset;
            StatusMessage = $"Loaded profile '{preset.Name}'.";
            Log("Import", preset.Name, StatusMessage, "Success");
        }
        catch (Exception ex)
        {
            StatusMessage = "Could not read that profile.";
            Log("Import", Path.GetFileName(dlg.FileName), ex.Message, "Error");
        }
    }

    public void RestartAsAdmin()
    {
        if (SystemInfo.IsAdmin) return;
        if (SystemInfoService.RestartAsAdmin()) Application.Current.Shutdown();
        else StatusMessage = "Elevation was cancelled.";
    }

    // ── Helpers ────────────────────────────────────────────
    private static string FirstLine(string s, string fallback = "")
    {
        var text = CleanCliXml(s);
        if (string.IsNullOrWhiteSpace(text))
            text = CleanCliXml(fallback);
        if (string.IsNullOrWhiteSpace(text))
            return "Unknown error";

        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        return line.Length > 90 ? line[..90] + "…" : line;
    }

    private static string CleanCliXml(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        if (!s.Contains("#< CLIXML", StringComparison.Ordinal)) return s.Trim();
        var lines = s.Split('\n')
            .Where(l => !l.TrimStart().StartsWith("#< CLIXML", StringComparison.Ordinal) &&
                        !l.TrimStart().StartsWith("<Objs", StringComparison.Ordinal))
            .ToList();
        return string.Join('\n', lines).Trim();
    }

    private void NotifyHero()
    {
        OnPropertyChanged(nameof(HeroTitle));
        OnPropertyChanged(nameof(HeroSubtitle));
    }

    private void NotifyScore()
    {
        OnPropertyChanged(nameof(AppliedCount));
        OnPropertyChanged(nameof(Score));
        NotifyHero();
    }

    private void NotifyPlan()
    {
        OnPropertyChanged(nameof(PlanCount));
        OnPropertyChanged(nameof(PlanForward));
        OnPropertyChanged(nameof(PlanBack));
        OnPropertyChanged(nameof(PlanAdmin));
        OnPropertyChanged(nameof(PlanModerate));
        OnPropertyChanged(nameof(HasPlan));
        OnPropertyChanged(nameof(PlanNeedsAdmin));
        OnPropertyChanged(nameof(ProjectedScore));
        OnPropertyChanged(nameof(ReviewButtonText));
        OnPropertyChanged(nameof(ApplyButtonText));
    }

    private void Log(string action, string target, string detail, string level)
        => ActivityLog.Insert(0, new ActivityEntry { Action = action, Target = target, Detail = detail, Level = level });
}
