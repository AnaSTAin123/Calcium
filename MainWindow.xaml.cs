using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Calcium.Controls;
using Calcium.Models;
using Calcium.Services;
using Calcium.ViewModels;

namespace Calcium;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;

        _vm.PropertyChanged += Vm_PropertyChanged;
        SourceInitialized += (_, _) => WindowBackdropHelper.ApplyModernChrome(this);
        StateChanged += (_, _) => Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        Loaded += async (_, _) => await _vm.ScanAsync();
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Score))
            AnimateRing(_vm.Score / 100.0);
        else if (e.PropertyName == nameof(MainViewModel.ScanDone) && _vm.IsScanning && _vm.AllItems.Count > 0)
            AnimateRing((double)_vm.ScanDone / _vm.AllItems.Count, 250);
    }

    private void AnimateRing(double to, int ms = 1100)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        ScoreArc.BeginAnimation(Arc.ProgressProperty, anim);
    }

    // Section navigation
    private void NavSection_Checked(object s, RoutedEventArgs e)
    {
        if (s is RadioButton { Tag: string tag }) _vm.ActiveSection = tag;
    }

    private void OpenDriftGuard_Click(object s, RoutedEventArgs e)
    {
        NavDrift.IsChecked = true;
        _vm.ActiveSection = "Drift";
    }

    // Refine flow
    private async void Scan_Click(object s, RoutedEventArgs e) => await _vm.ScanAsync();
    private void GoReview_Click(object s, RoutedEventArgs e) => _vm.GoToReview();
    private void StepScan_Click(object s, RoutedEventArgs e) => _vm.GoToScan();
    private void StepReview_Click(object s, RoutedEventArgs e) => _vm.GoToReview();
    private async void Apply_Click(object s, RoutedEventArgs e) => await _vm.ApplyPlanAsync();
    private async void Undo_Click(object s, RoutedEventArgs e) => await _vm.UndoLastAsync();
    private void Finish_Click(object s, RoutedEventArgs e) => _vm.GoToScan();

    private void Filter_Checked(object s, RoutedEventArgs e)
    {
        if (s is RadioButton { Tag: string tag }) _vm.Filter = tag;
    }

    private void SelectAllVisible_Click(object s, RoutedEventArgs e) => _vm.SelectAllVisible();
    private void ClearVisibleChanges_Click(object s, RoutedEventArgs e) => _vm.ClearVisibleChanges();

    // Profiles & Script Export
    private void Export_Click(object s, RoutedEventArgs e) => _vm.ExportPlan();
    private void Import_Click(object s, RoutedEventArgs e) => _vm.ImportPlan();
    private void ExportPs1_Click(object s, RoutedEventArgs e) => _vm.ExportPowerShellScript();

    // Apps (winget + startup + installed)
    private void AppsTab_Checked(object s, RoutedEventArgs e)
    {
        if (s is RadioButton { Tag: string tag }) _vm.AppsTab = tag;
    }

    private void AppFilter_Checked(object s, RoutedEventArgs e)
    {
        if (s is RadioButton { Tag: string tag }) _vm.AppFilter = tag;
    }

    private async void InstallApps_Click(object s, RoutedEventArgs e) => await _vm.InstallSelectedAppsAsync();
    private async void UninstallApps_Click(object s, RoutedEventArgs e) => await _vm.UninstallSelectedAppsAsync();
    private async void UpgradeAllApps_Click(object s, RoutedEventArgs e) => await _vm.UpgradeAllAppsAsync();
    private void SelectAllApps_Click(object s, RoutedEventArgs e) => _vm.SelectAllVisibleApps();
    private void ClearApps_Click(object s, RoutedEventArgs e) => _vm.ClearSelectedApps();

    private void RefreshStartupInstalled_Click(object s, RoutedEventArgs e)
    {
        _vm.RefreshStartupAndInstalled();
        _vm.StatusMessage = $"Refreshed — {_vm.AllStartupItems.Count} startup items, {_vm.InstalledAppsCount} installed apps.";
    }

    private void StartupToggle_Click(object s, RoutedEventArgs e)
    {
        if (s is System.Windows.Controls.Primitives.ToggleButton tb && tb.DataContext is StartupEntry entry)
            _vm.ToggleStartupItem(entry, tb.IsChecked == true);
    }

    private async void UninstallInstalledApp_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: InstalledAppEntry app })
            await _vm.UninstallInstalledAppAsync(app);
    }

    private async void RefreshTasks_Click(object s, RoutedEventArgs e) => await _vm.ScanScheduledTasksAsync();
    private async void DisableAllTasks_Click(object s, RoutedEventArgs e) => await _vm.DisableAllActiveTasksAsync();

    private async void TaskToggle_Click(object s, RoutedEventArgs e)
    {
        if (s is System.Windows.Controls.Primitives.ToggleButton tb && tb.DataContext is ScheduledTaskItem task)
            await _vm.ToggleScheduledTaskAsync(task, tb.IsChecked == true);
    }

    // Updates, DNS & Fixes
    private async void UpdatePolicy_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { Tag: string policy }) await _vm.ApplyUpdatePolicyAsync(policy);
    }

    private async void DnsPreset_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { Tag: string preset }) await _vm.ApplyDnsAsync(preset);
    }

    private async void BenchmarkDns_Click(object s, RoutedEventArgs e) => await _vm.BenchmarkDnsAsync();
    private async void ApplyFastestDns_Click(object s, RoutedEventArgs e) => await _vm.ApplyFastestDnsAsync();

    private async void RunFix_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: SystemFixItem fix }) await _vm.RunFixAsync(fix);
    }

    // Drift Guard
    private void SaveBaseline_Click(object s, RoutedEventArgs e) => _vm.SaveSnapshot(asBaseline: true);
    private void SaveSnapshot_Click(object s, RoutedEventArgs e) => _vm.SaveSnapshot(asBaseline: false);
    private async void ReenforceDrift_Click(object s, RoutedEventArgs e)
    {
        NavRefine.IsChecked = true;
        await _vm.ReenforceBaselineAsync();
    }

    private void SetBaseline_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: SnapshotRecord snap }) _vm.SetAsBaseline(snap);
    }

    private void DeleteSnapshot_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: SnapshotRecord snap }) _vm.DeleteSnapshot(snap);
    }

    // Autounattend.xml Generator
    private void CopyUnattend_Click(object s, RoutedEventArgs e) => _vm.CopyAutounattendXml();
    private void ExportUnattend_Click(object s, RoutedEventArgs e) => _vm.ExportAutounattendXml();

    // Top bar
    private void Elevate_Click(object s, RoutedEventArgs e) => _vm.RestartAsAdmin();
    private void Activity_Click(object s, RoutedEventArgs e) => _vm.IsActivityOpen = !_vm.IsActivityOpen;
    private void ActivityScrim_MouseDown(object s, MouseButtonEventArgs e) => _vm.IsActivityOpen = false;

    private async void RollbackSession_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: RollbackSession session })
            await _vm.RollbackSessionAsync(session);
    }

    private void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object s, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object s, RoutedEventArgs e) => Close();
}
