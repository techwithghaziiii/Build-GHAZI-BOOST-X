using System.Diagnostics;
using GhaziBoostX.Core.Windows;

namespace GhaziBoostX.Desktop.Services;

public sealed record GameLoopInstall(string Path, string Source);

/// <summary>
/// GameLoop detection is HEURISTIC: it looks at well-known folders and at running emulator processes.
/// It has not been verified against every GameLoop build, so the user can always choose the folder manually.
/// </summary>
public sealed class GameLoopService
{
    private static readonly string[] MarkerFiles = { "AppMarket.exe", "AndroidEmulator.exe", "AndroidEmulatorEn.exe", "aow_exe.exe" };
    private static readonly string[] ProcessNames = { "AndroidEmulator", "AndroidEmulatorEn", "AndroidEmulatorEx", "AppMarket", "aow_exe" };

    public string? InstallPath { get; private set; }

    public void SetPath(string? path) => InstallPath = string.IsNullOrWhiteSpace(path) ? null : path;

    public static bool LooksLikeInstall(string dir)
    {
        if (!Directory.Exists(dir)) return false;
        try
        {
            return MarkerFiles.Any(m => File.Exists(System.IO.Path.Combine(dir, m)))
                   || Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly).Any(f =>
                          MarkerFiles.Contains(System.IO.Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    public IReadOnlyList<GameLoopInstall> Detect()
    {
        var found = new List<GameLoopInstall>();
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        var candidates = new List<string>
        {
            System.IO.Path.Combine(pf, "TxGameAssistant", "ui"),
            System.IO.Path.Combine(pf86, "TxGameAssistant", "ui"),
            System.IO.Path.Combine(pf, "TxGameAssistant"),
            System.IO.Path.Combine(pf86, "TxGameAssistant"),
        };
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            candidates.Add(System.IO.Path.Combine(drive.RootDirectory.FullName, "TxGameAssistant", "ui"));
            candidates.Add(System.IO.Path.Combine(drive.RootDirectory.FullName, "Program Files", "TxGameAssistant", "ui"));
        }

        foreach (var c in candidates.Distinct(StringComparer.OrdinalIgnoreCase).Where(LooksLikeInstall))
            found.Add(new GameLoopInstall(c, "known folder"));

        // Running emulator process => its folder is an install, even in a custom location.
        foreach (var p in RunningCandidateProcesses())
        {
            try
            {
                var dir = System.IO.Path.GetDirectoryName(p.MainModule?.FileName);
                if (dir != null && !found.Any(f => f.Path.Equals(dir, StringComparison.OrdinalIgnoreCase)))
                    found.Add(new GameLoopInstall(dir, "running process"));
            }
            catch { /* access denied (elevated process): skip */ }
            finally { p.Dispose(); }
        }
        return found;
    }

    private static IEnumerable<Process> RunningCandidateProcesses() =>
        ProcessNames.SelectMany(n => Process.GetProcessesByName(n));

    /// <summary>
    /// Processes verified as belonging to THIS install: the executable path must be inside the install folder.
    /// Name match alone is never enough, so unrelated processes are never touched.
    /// </summary>
    public IReadOnlyList<Process> GetVerifiedProcesses()
    {
        var result = new List<Process>();
        if (InstallPath is null) return result;
        var root = InstallPath;
        // Some builds keep helper processes one level above the 'ui' folder.
        var parent = System.IO.Path.GetDirectoryName(InstallPath.TrimEnd('\\', '/'));
        var roots = new List<string> { root };
        if (parent != null && System.IO.Path.GetFileName(parent).Equals("TxGameAssistant", StringComparison.OrdinalIgnoreCase))
            roots.Add(parent);

        foreach (var p in RunningCandidateProcesses())
        {
            try
            {
                var file = p.MainModule?.FileName;
                if (file != null && roots.Any(r => PathGuard.IsUnderRoot(file, r))) { result.Add(p); continue; }
            }
            catch { /* cannot inspect => cannot verify => do not touch */ }
            p.Dispose();
        }
        return result;
    }

    public bool IsRunning() { var v = GetVerifiedProcesses(); var r = v.Count > 0; foreach (var p in v) p.Dispose(); return r; }

    public bool Launch()
    {
        if (InstallPath is null) return false;
        var exe = new[] { "AppMarket.exe" }.Select(n => System.IO.Path.Combine(InstallPath, n)).FirstOrDefault(File.Exists);
        if (exe is null) return false;
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = InstallPath });
        return true;
    }

    /// <summary>Polite shutdown first. Returns how many verified processes are still running afterwards.</summary>
    public async Task<int> CloseNormallyAsync(int waitMs = 8000)
    {
        var procs = GetVerifiedProcesses();
        foreach (var p in procs) { try { p.CloseMainWindow(); } catch { } }
        var deadline = DateTime.UtcNow.AddMilliseconds(waitMs);
        while (DateTime.UtcNow < deadline && procs.Any(p => { try { return !p.HasExited; } catch { return false; } }))
            await Task.Delay(250);
        var left = procs.Count(p => { try { return !p.HasExited; } catch { return false; } });
        foreach (var p in procs) p.Dispose();
        return left;
    }

    /// <summary>Force-closes only verified processes. The caller must have shown a confirmation dialog first.</summary>
    public int ForceClose()
    {
        int killed = 0;
        foreach (var p in GetVerifiedProcesses())
        {
            try { p.Kill(true); killed++; }
            catch (Exception ex) { Infrastructure.Log.Error($"Force close failed for {p.Id}", ex); }
            finally { p.Dispose(); }
        }
        return killed;
    }
}
