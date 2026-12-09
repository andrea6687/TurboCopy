namespace TurboCopy.Core;

internal static class ExtendedPath
{
    public static StringComparison Comparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static string ForIo(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Empty path.", nameof(path));

        if (!OperatingSystem.IsWindows())
            return Path.GetFullPath(path);

        var full = ToAbsoluteWindows(path);
        if (!full.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            full = full.Replace('/', '\\');
            full = full.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\\?\UNC\" + full[2..]
                : @"\\?\" + full;
        }

        var normalized = Path.GetFullPath(full);
        if (normalized.StartsWith(@"\\?\", StringComparison.Ordinal))
            return normalized;
        if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
            return @"\\?\UNC\" + normalized[2..];
        return @"\\?\" + normalized;
    }

    public static string Logical(string path)
    {
        var io = ForIo(path);
        if (!OperatingSystem.IsWindows())
            return io.Length > 1 ? io.TrimEnd('/') : io;

        string logical;
        if (io.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            logical = @"\\" + io[8..];
        else if (io.StartsWith(@"\\?\", StringComparison.Ordinal))
            logical = io[4..];
        else
            logical = io;

        if (logical.Length > 3)
            logical = logical.TrimEnd('\\');
        return logical;
    }

    public static string Canonical(string path) => Resolve(Logical(path), 0);

    public static bool IsSameOrInside(string destination, string source)
    {
        if (string.Equals(destination, source, Comparison))
            return true;
        var sep = OperatingSystem.IsWindows() ? '\\' : '/';
        var prefix = source.Length > 0 && source[^1] == sep ? source : source + sep;
        return destination.StartsWith(prefix, Comparison);
    }

    private static string ToAbsoluteWindows(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || Path.IsPathFullyQualified(path))
            return path;
        return Path.GetFullPath(path);
    }

    private static string Resolve(string logical, int depth)
    {
        if (depth > 64 || string.IsNullOrEmpty(logical))
            return logical;
        try
        {
            if (Directory.Exists(logical) || File.Exists(logical))
            {
                var resolved = Directory.Exists(logical)
                    ? Directory.ResolveLinkTarget(logical, returnFinalTarget: true)
                    : File.ResolveLinkTarget(logical, returnFinalTarget: true);
                return resolved == null ? logical : Logical(resolved.FullName);
            }

            var parent = Path.GetDirectoryName(logical);
            var name = Path.GetFileName(logical);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(name))
                return logical;

            var resolvedParent = Resolve(parent, depth + 1);
            if (string.Equals(resolvedParent, parent, Comparison))
                return logical;

            var combined = Path.Combine(resolvedParent, name);
            if (string.Equals(combined, logical, Comparison))
                return logical;
            return Resolve(combined, depth + 1);
        }
        catch (Exception)
        {
            return logical;
        }
    }
}
