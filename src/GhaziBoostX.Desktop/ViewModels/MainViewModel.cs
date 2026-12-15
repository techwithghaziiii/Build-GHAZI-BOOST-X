using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using GhaziBoostX.Core.Benchmark;
using GhaziBoostX.Core.Hardware;
using GhaziBoostX.Core.Profiles;
using GhaziBoostX.Core.Restore;
using GhaziBoostX.Core.Thermal;
using GhaziBoostX.Core.Windows;
using GhaziBoostX.Desktop.Infrastructure;
using GhaziBoostX.Desktop.Services;

namespace GhaziBoostX.Desktop.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly MetricsService _metrics = new();
    private readonly ThermalGuard _thermal = new();
    private readonly GameProfileCatalog _catalog = new();
    private readonly GameLoopService _gameLoop = new();
    private readonly CleanerService _cleaner = new();
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly ChangeJournal _journal;
    private readonly PowerPlanService _power;
    private readonly ProcessPriorityService _priority;
    private readonly BenchmarkService _bench;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _sampling;
    private CancellationTokenSource? _cleanCts;

    public MainViewModel()
    {
        _journal = new ChangeJournal(AppPaths.Journal, new IChangeHandler[] { new PowerPlanHandler(), new ProcessPriorityHandler() });
        _power = new PowerPlanService(_journal);
        _priority = new ProcessPriorityService(_journal);
        _bench = new BenchmarkService(_metrics);

        Games = new ObservableCollection<GameProfile>(_catalog.All);
        _selectedGame = _catalog.Find(_settings.SelectedGameId) ?? Games[0];

        BoostCommand = new AsyncCommand(BoostAsync, OnError);
        RestoreAllCommand = new AsyncCommand(RestoreAllAsync, OnError);
        UndoLastCommand = new AsyncCommand(UndoLastAsync, OnError);
        DetectGameLoopCommand = new AsyncCommand(DetectGameLoopAsync, OnError);
        BrowseGameLoopCommand = new RelayCommand(_ => BrowseGameLoop());
        LaunchGameLoopCommand = new RelayCommand(_ => LaunchGameLoop());
        CloseGameLoopCommand = new AsyncCommand(CloseGameLoopAsync, OnError);
        ScanCommand = new AsyncCommand(ScanAsync, OnError);
        CleanCommand = new AsyncCommand(CleanAsync, OnError);
        CancelCleanCommand = new RelayCommand(_ => _cleanCts?.Cancel());
        CaptureBeforeCommand = new AsyncCommand(() => CaptureAsync(true), OnError);
        CaptureAfterCommand = new AsyncCommand(() => CaptureAsync(false), OnError);
        ExportCommand = new RelayCommand(p => Export(p as string));
        PowerPlanCommand = new AsyncCommand(RefreshPowerAsync, OnError);

        CleanCategories = new ObservableCollection<CleanCategory>(CleanerService.BuildCategories());

        _gameLoop.SetPath(_settings.GameLoopPath);
        RefreshGameLoopStatus();
        RefreshPending();

        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();
        _ = InitAsync();
    }

    // ---------- navigation ----------
    private int _page;
    public int Page { get => _page; set => Set(ref _page, value); }
    public RelayCommand NavigateCommand => new(p => Page = int.Parse((string)p!));

    // ---------- status ----------
    private string _status = "Ready.";
    public string Status { get => _status; set => Set(ref _status, value); }
    private void OnError(Exception ex)
    {
        Log.Error("Operation failed", ex);
        Status = $"Failed: {ex.Message}";
        MessageBox.Show(ex.Message, "GHAZI BOOST X", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ---------- hardware ----------
    private string _hardwareText = "Detecting hardware...";
    public string HardwareText { get => _hardwareText; set => Set(ref _hardwareText, value); }
    private string _tierText = "";
    public string TierText { get => _tierText; set => Set(ref _tierText, value); }
    private HardwareClassification? _classification;

    private string _powerText = "";
    public string PowerText { get => _powerText; set => Set(ref _powerText, value); }
    public AsyncCommand PowerPlanCommand { get; }

    private async Task InitAsync()
    {
        var hw = await Task.Run(HardwareReader.Read);
        _classification = HardwareClassifier.Classify(hw);
        HardwareText = $"CPU: {Or(hw.CpuName)}  ({hw.CpuCores} cores / {hw.CpuThreads} threads)\n" +
                       $"GPU: {Or(hw.GpuName)}\nRAM: {hw.TotalRamMb / 1024.0:0.#} GB\n" +
                       $"OS: {Environment.OSVersion.VersionString}";
        TierText = $"Detected tier: {_classification.Tier}\n" + string.Join("\n", _classification.Reasons.Select(r => "• " + r));
        RaiseRecommendation();
        await RefreshPowerAsync();
        Log.Info($"Hardware detected: {hw.CpuName} | {hw.GpuName} | tier {_classification.Tier}");
    }

    private static string Or(string s) => string.IsNullOrWhiteSpace(s) ? "not detected" : s;

    private async Task RefreshPowerAsync()
    {
        try { var a = await _power.GetActiveAsync(); PowerText = a is null ? "Power plan: unknown" : $"Power plan: {a.Name}"; }
        catch (Exception ex) { PowerText = "Power plan: unavailable"; Log.Error("Power plan read failed", ex); }
    }

    // ---------- live metrics + thermal ----------
    private string _cpuText = "-", _gpuText = "-", _ramText = "-", _diskText = "-", _cpuTempText = "-", _gpuTempText = "-", _vramText = "-";
    private double _cpuValue, _ramValue;
    public string CpuText { get => _cpuText; set => Set(ref _cpuText, value); }
    public string GpuText { get => _gpuText; set => Set(ref _gpuText, value); }
    public string RamText { get => _ramText; set => Set(ref _ramText, value); }
    public string DiskText { get => _diskText; set => Set(ref _diskText, value); }
    public string CpuTempText { get => _cpuTempText; set => Set(ref _cpuTempText, value); }
    public string GpuTempText { get => _gpuTempText; set => Set(ref _gpuTempText, value); }
    public string VramText { get => _vramText; set => Set(ref _vramText, value); }
    public double CpuValue { get => _cpuValue; set => Set(ref _cpuValue, value); }
    public double RamValue { get => _ramValue; set => Set(ref _ramValue, value); }

    private string _thermalMessage = "Waiting for first reading...";
    private string _thermalAdvice = "";
    private bool _thermalAlert;
    public string ThermalMessage { get => _thermalMessage; set => Set(ref _thermalMessage, value); }
    public string ThermalAdvice { get => _thermalAdvice; set => Set(ref _thermalAdvice, value); }
    public bool ThermalAlert { get => _thermalAlert; set => Set(ref _thermalAlert, value); }

    private static string P(double? v, string unit = "%") => v is null ? "not available" : $"{v:0.#} {unit}";

    private async Task TickAsync()
    {
        if (_sampling) return;
        _sampling = true;
        try
        {
            var s = await Task.Run(_metrics.Sample);
            CpuText = P(s.Cpu); CpuValue = s.Cpu ?? 0;
            GpuText = P(s.Gpu);
            RamText = s.Ram is null ? "not available" : $"{s.Ram:0}%  ({(s.AvailableRamMb ?? 0) / 1024:0.0} GB free)"; RamValue = s.Ram ?? 0;
            DiskText = P(s.Disk);
            CpuTempText = P(s.CpuTemp, "°C");
            GpuTempText = P(s.GpuTemp, "°C");
            VramText = s.VramUsedMb is null ? "not available" : $"{s.VramUsedMb:0} / {s.VramTotalMb:0} MB";

            var a = _thermal.Evaluate(new ThermalReading(s.CpuTemp, s.GpuTemp, DateTimeOffset.Now));
            ThermalMessage = a.Message;
            ThermalAdvice = a.Recommendation ?? "";
            ThermalAlert = a.Level >= ThermalLevel.Hot;
            RefreshGameLoopStatus();
        }
        catch (Exception ex) { Log.Error("Sampling failed", ex); }
        finally { _sampling = false; }
    }

    // ---------- game profiles + boost ----------
    public ObservableCollection<GameProfile> Games { get; }
    private GameProfile _selectedGame;
    public GameProfile SelectedGame
    {
        get => _selectedGame;
        set { if (Set(ref _selectedGame, value)) { _settings.SelectedGameId = value.Id; _settings.Save(); RaiseRecommendation(); } }
    }

    public string RecommendationText
    {
        get
        {
            var tier = _classification?.Tier ?? HardwareTier.Unknown;
            var rec = SelectedGame.ForTier(tier);
            var head = $"{SelectedGame.DisplayName}\n{SelectedGame.Notes}\n\n";
            if (rec is null) return head + "No recommendation: your hardware tier could not be determined, so nothing is guessed.";
            var lines = rec.Settings.Select(s => $"• {s.Key}: {s.Value}  [{Label(s.Support)}]\n    {s.Explanation}");
            return head + $"Tier {tier}: suggested starting point {rec.RecommendedResolution} / {rec.RecommendedFpsCap} FPS cap (not a guarantee).\n\n" + string.Join("\n", lines);
        }
    }
    private static string Label(SettingSupport s) => s switch
    {
        SettingSupport.AppliedByWindowsSetting => "applied by this app, reversible",
        SettingSupport.ManualInGameUi => "set manually in the game/emulator",
        _ => "unsupported"
    };
    private void RaiseRecommendation() => Raise(nameof(RecommendationText));

    public AsyncCommand BoostCommand { get; }

    private async Task BoostAsync()
    {
        var tier = _classification?.Tier ?? HardwareTier.Unknown;
        var rec = SelectedGame.ForTier(tier);
        if (rec is null) { Status = "Smart Boost skipped: hardware tier unknown, no changes made."; return; }

        var plans = await _power.ListAsync();
        var active = await _power.GetActiveAsync();
        var wantName = rec.Settings.First(s => s.Key == "PowerPlan").Value;
        var wantGuid = wantName == "Balanced" ? PowerCfgParser.BalancedGuid : PowerCfgParser.HighPerformanceGuid;
        var plan = plans.FirstOrDefault(p => p.Guid == wantGuid);
        var procs = _gameLoop.GetVerifiedProcesses();
        var target = rec.Settings.First(s => s.Key == "ProcessPriority").Value == "AboveNormal" ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal;

        var plan1 = plan is null ? $"• Power plan '{wantName}' is not installed on this PC: skipped."
                  : plan.Guid == active?.Guid ? $"• Power plan already '{plan.Name}': no change."
                  : $"• Power plan: {active?.Name} → {plan.Name}";
        var plan2 = procs.Count == 0 ? "• GameLoop is not running (or not detected): no process priority change."
                  : $"• Priority of {procs.Count} verified GameLoop process(es) → {target}";
        if (MessageBox.Show($"Smart Boost for {SelectedGame.DisplayName} will:\n\n{plan1}\n{plan2}\n\nEverything can be undone with Emergency Restore. Continue?",
                "Confirm Smart Boost", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        { foreach (var p in procs) p.Dispose(); Status = "Smart Boost cancelled."; return; }

        var done = new List<string>();
        if (plan is not null && await _power.SetActiveAsync(plan)) done.Add($"power plan set to {plan.Name}");
        var changed = _priority.Apply(procs, target);
        if (changed.Count > 0) done.Add($"{changed.Count} process priority change(s)");
        foreach (var p in procs) p.Dispose();

        if (done.Count > 0) { _settings.LastOptimization = DateTimeOffset.Now; _settings.Save(); }
        Status = done.Count == 0 ? "No setting needed changing. Nothing was modified." : "Applied: " + string.Join(", ", done) + ".";
        Log.Info(Status);
        RefreshPending();
        await RefreshPowerAsync();
    }

    // ---------- restore ----------
    public ObservableCollection<string> PendingChanges { get; } = new();
    private string _restoreReport = "";
    public string RestoreReportText { get => _restoreReport; set => Set(ref _restoreReport, value); }
    public AsyncCommand RestoreAllCommand { get; }
    public AsyncCommand UndoLastCommand { get; }

    private void RefreshPending()
    {
        PendingChanges.Clear();
        foreach (var r in _journal.Pending.Reverse())
            PendingChanges.Add($"{r.Timestamp.LocalDateTime:g}  {r.Category}: {r.Target}   {r.PreviousValue} → {r.NewValue}" + (r.RevertError is null ? "" : $"   (last revert failed: {r.RevertError})"));
        RaiseLastOpt();
    }

    private string RestoreSummary(RestoreReport r) =>
        r.NothingToRestore ? "Nothing to restore: no changes made by this app are pending."
        : $"Restored {r.Succeeded} change(s)." + (r.Failed > 0 ? $" {r.Failed} could not be reverted: " + string.Join("; ", r.Items.Where(i => !i.Success).Select(i => i.Error)) : "");

    private async Task RestoreAllAsync()
    {
        if (_journal.Pending.Count > 0 &&
            MessageBox.Show($"Revert all {_journal.Pending.Count} change(s) made by GHAZI BOOST X?", "Emergency Restore", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var report = await _journal.RestoreAllAsync();
        RestoreReportText = Status = RestoreSummary(report);
        Log.Info(Status);
        RefreshPending();
        await RefreshPowerAsync();
    }

    private async Task UndoLastAsync()
    {
        var report = await _journal.UndoLastAsync();
        RestoreReportText = Status = RestoreSummary(report);
        RefreshPending();
        await RefreshPowerAsync();
    }

    public string LastOptimizationText => _settings.LastOptimization is { } d ? $"Last optimization: {d.LocalDateTime:g}" : "Last optimization: never";
    private void RaiseLastOpt() => Raise(nameof(LastOptimizationText));

    // ---------- GameLoop ----------
    private string _gameLoopStatus = "";
    public string GameLoopStatus { get => _gameLoopStatus; set => Set(ref _gameLoopStatus, value); }
    public AsyncCommand DetectGameLoopCommand { get; }
    public RelayCommand BrowseGameLoopCommand { get; }
    public RelayCommand LaunchGameLoopCommand { get; }
    public AsyncCommand CloseGameLoopCommand { get; }

    private void RefreshGameLoopStatus()
    {
        GameLoopStatus = _gameLoop.InstallPath is null
            ? "GameLoop: not found. Use Detect or Browse to select the install folder."
            : $"GameLoop folder: {_gameLoop.InstallPath}\nStatus: {(_gameLoop.IsRunning() ? "running" : "not running")}";
    }

    private async Task DetectGameLoopAsync()
    {
        var found = await Task.Run(_gameLoop.Detect);
        if (found.Count == 0) { Status = "No GameLoop installation was detected. Please choose the folder manually."; return; }
        _gameLoop.SetPath(found[0].Path);
        _settings.GameLoopPath = found[0].Path; _settings.Save();
        RefreshGameLoopStatus();
        Status = $"Found {found.Count} candidate(s). Using {found[0].Path} ({found[0].Source}).";
    }

    private void BrowseGameLoop()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select the GameLoop install folder" };
        if (dlg.ShowDialog() != true) return;
        if (!GameLoopService.LooksLikeInstall(dlg.FolderName) &&
            MessageBox.Show("This folder does not contain known GameLoop files. Use it anyway?", "Unverified folder", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _gameLoop.SetPath(dlg.FolderName); _settings.GameLoopPath = dlg.FolderName; _settings.Save();
        RefreshGameLoopStatus();
    }

    private void LaunchGameLoop() =>
        Status = _gameLoop.Launch() ? "GameLoop launch requested." : "Could not launch: AppMarket.exe was not found in the selected folder.";

    private async Task CloseGameLoopAsync()
    {
        if (!_gameLoop.IsRunning()) { Status = "GameLoop is not running."; return; }
        var left = await _gameLoop.CloseNormallyAsync();
        if (left == 0) { Status = "GameLoop closed normally."; return; }
        if (MessageBox.Show($"{left} GameLoop process(es) did not close. Force close only those verified processes from the GameLoop folder? Unsaved data may be lost.",
                "Force close", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { Status = "Force close cancelled."; return; }
        Status = $"Force closed {_gameLoop.ForceClose()} process(es).";
    }

    // ---------- cleaner ----------
    public ObservableCollection<CleanCategory> CleanCategories { get; }
    private string _cleanSummary = "Run a scan to preview what can be cleaned.";
    private int _cleanProgress;
    public string CleanSummary { get => _cleanSummary; set => Set(ref _cleanSummary, value); }
    public int CleanProgress { get => _cleanProgress; set => Set(ref _cleanProgress, value); }
    public AsyncCommand ScanCommand { get; }
    public AsyncCommand CleanCommand { get; }
    public RelayCommand CancelCleanCommand { get; }

    private async Task ScanAsync()
    {
        CleanSummary = "Scanning...";
        await _cleaner.ScanAsync(CleanCategories, CancellationToken.None);
        CleanSummary = string.Join("\n", CleanCategories.Select(c => $"• {c.Name}: {c.Files.Count} files, {c.TotalBytes / 1024.0 / 1024:0.0} MB" + (c.Warning.Length > 0 ? $"  ⚠ {c.Warning}" : ""))) +
                       $"\n\nPotential recovery: {CleanCategories.Sum(c => c.TotalBytes) / 1024.0 / 1024:0.0} MB. Files edited in the last hour are excluded.";
    }

    private async Task CleanAsync()
    {
        var total = CleanCategories.Sum(c => c.TotalBytes);
        if (total == 0) { Status = "Nothing to clean. Run a scan first."; return; }
        if (MessageBox.Show($"Permanently delete the scanned files ({total / 1024.0 / 1024:0.0} MB)? Locked files are skipped. This cannot be undone.",
                "Confirm cleanup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _cleanCts = new CancellationTokenSource();
        var r = await _cleaner.CleanAsync(CleanCategories, new Progress<int>(p => CleanProgress = p), _cleanCts.Token);
        CleanSummary = Status = $"Deleted {r.Deleted} files, freed {r.BytesFreed / 1024.0 / 1024:0.0} MB. Skipped {r.Skipped} (in use or protected).";
        Log.Info(Status);
        foreach (var c in CleanCategories) c.Files.Clear();
    }

    // ---------- benchmark ----------
    private BenchmarkSnapshot? _before, _after;
    private BenchmarkComparison? _comparison;
    private string _benchText = "Capture a BEFORE run, apply Smart Boost, then capture an AFTER run (15 seconds each). Keep the same workload running during both.";
    private int _benchProgress;
    public string BenchText { get => _benchText; set => Set(ref _benchText, value); }
    public int BenchProgress { get => _benchProgress; set => Set(ref _benchProgress, value); }
    public AsyncCommand CaptureBeforeCommand { get; }
    public AsyncCommand CaptureAfterCommand { get; }
    public RelayCommand ExportCommand { get; }

    private async Task CaptureAsync(bool before)
    {
        var active = (await _power.GetActiveAsync())?.Name;
        var snap = await _bench.CaptureAsync(before ? "before" : "after", $"{SelectedGame.DisplayName} / plan {active}", 15, new Progress<int>(p => BenchProgress = p), CancellationToken.None);
        if (before) { _before = snap; _after = null; _comparison = null; BenchText = "BEFORE captured. Now apply Smart Boost, then capture AFTER."; return; }
        _after = snap;
        if (_before is null) { BenchText = "AFTER captured, but there is no BEFORE run to compare with."; return; }
        _comparison = BenchmarkComparer.Compare(_before, _after);
        BenchText = BenchmarkService.ToText(_comparison);
    }

    private void Export(string? format)
    {
        if (_comparison is null) { Status = "Nothing to export: capture BEFORE and AFTER first."; return; }
        var (content, ext) = format switch { "csv" => (BenchmarkService.ToCsv(_comparison), "csv"), "json" => (BenchmarkService.ToJson(_comparison), "json"), _ => (BenchmarkService.ToText(_comparison), "txt") };
        var path = System.IO.Path.Combine(AppPaths.Reports, $"benchmark-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}");
        File.WriteAllText(path, content);
        Status = $"Report saved: {path}";
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    public void Dispose() { _timer.Stop(); _metrics.Dispose(); }
}
