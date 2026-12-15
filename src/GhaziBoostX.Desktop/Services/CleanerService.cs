using GhaziBoostX.Core.Windows;

namespace GhaziBoostX.Desktop.Services;

public sealed record CleanFile(string Path, long Size);

public sealed class CleanCategory
{
    public required string Name { get; init; }
    public required string Root { get; init; }
    public string Pattern { get; init; } = "*";
    public bool Recursive { get; init; } = true;
    public string Warning { get; init; } = "";
    public List<CleanFile> Files { get; } = new();
    public long TotalBytes => Files.Sum(f => f.Size);
}

public sealed record CleanResult(int Deleted, long BytesFreed, int Skipped);

/// <summary>
/// Only fixed, allowlisted cache/temp folders are ever scanned. Files changed in the last hour and
/// files that are locked are skipped. Nothing is deleted without an explicit call after the preview.
/// </summary>
public sealed class CleanerService
{
    private static readonly TimeSpan MinAge = TimeSpan.FromHours(1);

    public static IReadOnlyList<CleanCategory> BuildCategories()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new List<CleanCategory>
        {
            new() { Name = "User temporary files", Root = System.IO.Path.GetTempPath() },
            new() { Name = "DirectX shader cache", Root = System.IO.Path.Combine(local, "D3DSCache"),
                    Warning = "Shaders are rebuilt on next launch; the first run may stutter briefly." },
            new() { Name = "Thumbnail cache", Root = System.IO.Path.Combine(local, "Microsoft", "Windows", "Explorer"),
                    Pattern = "thumbcache_*.db", Recursive = false },
            new() { Name = "Windows error reports", Root = System.IO.Path.Combine(local, "Microsoft", "Windows", "WER") },
            new() { Name = "Old crash dumps", Root = System.IO.Path.Combine(local, "CrashDumps"), Pattern = "*.dmp" },
        };
    }

    public Task ScanAsync(IEnumerable<CleanCategory> categories, CancellationToken ct) => Task.Run(() =>
    {
        foreach (var c in categories)
        {
            c.Files.Clear();
            if (!Directory.Exists(c.Root)) continue;
            var opt = new EnumerationOptions
            {
                RecurseSubdirectories = c.Recursive,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint // never follow junctions/symlinks out of the root
            };
            foreach (var file in Directory.EnumerateFiles(c.Root, c.Pattern, opt))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var info = new FileInfo(file);
                    if (DateTime.UtcNow - info.LastWriteTimeUtc < MinAge) continue;
                    c.Files.Add(new CleanFile(file, info.Length));
                }
                catch { /* vanished or inaccessible */ }
            }
        }
    }, ct);

    public Task<CleanResult> CleanAsync(IEnumerable<CleanCategory> selected, IProgress<int>? progress, CancellationToken ct) => Task.Run(() =>
    {
        int deleted = 0, skipped = 0;
        long freed = 0;
        var all = selected.SelectMany(c => c.Files.Select(f => (c, f))).ToList();
        int i = 0;
        foreach (var (cat, file) in all)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(++i * 100 / Math.Max(1, all.Count));
            // Re-validate at delete time: path must still be inside the category root.
            if (!PathGuard.IsUnderRoot(file.Path, cat.Root)) { skipped++; continue; }
            try
            {
                File.Delete(file.Path); // throws IOException if in use => skipped
                deleted++;
                freed += file.Size;
            }
            catch { skipped++; }
        }
        return new CleanResult(deleted, freed, skipped);
    }, ct);
}
