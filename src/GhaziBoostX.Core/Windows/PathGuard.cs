namespace GhaziBoostX.Core.Windows;

/// <summary>Allowlist helper: a path may only be touched when it is inside an approved root.</summary>
public static class PathGuard
{
    public static string NormalizeRoot(string root) =>
        Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        + Path.DirectorySeparatorChar;

    /// <summary>True only if <paramref name="path"/> is strictly inside <paramref name="root"/> (".." is resolved first).</summary>
    public static bool IsUnderRoot(string path, string root)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(root)) return false;
        var full = Path.GetFullPath(path);
        return full.StartsWith(NormalizeRoot(root), StringComparison.OrdinalIgnoreCase);
    }
}
