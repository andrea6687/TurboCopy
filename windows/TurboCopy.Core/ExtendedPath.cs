using System.Runtime.InteropServices;
using System.Text;

namespace TurboCopy.Core;

internal static class ExtendedPath
{
    public static StringComparison Comparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static string ForIo(string path)
    {
        var full = NormalizeFullPath(path);
        if (!OperatingSystem.IsWindows())
            return full;

        if (full.StartsWith(@"\\", StringComparison.Ordinal))
            return @"\\?\UNC\" + full[2..];
        return @"\\?\" + full;
    }

    public static string Logical(string path) => NormalizeFullPath(path);

    public static string Canonical(string path) => Resolve(Logical(path), 0);

    /// <summary>
    /// True when <paramref name="destination"/> is the source directory or a subdirectory of it.
    /// Comparison is by normalized path components, so a sibling whose name only shares a string
    /// prefix (<c>src</c> and <c>src-dest</c>) is not inside.
    /// </summary>
    public static bool IsSameOrInside(string destination, string source)
    {
        var dst = Components(destination);
        var src = Components(source);
        if (dst.Count < src.Count)
            return false;
        for (var i = 0; i < src.Count; i++)
        {
            if (!string.Equals(dst[i], src[i], Comparison))
                return false;
        }
        return true;
    }

    private static string NormalizeFullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Empty path.", nameof(path));

        var stripped = StripDevicePrefix(path);
        if (OperatingSystem.IsWindows())
            stripped = stripped.Replace('/', '\\');

        string full;
        try
        {
            // GetFullPath without a \\?\ prefix collapses "." and ".." and makes the path absolute.
            // Applying \\?\ first disables that normalization, so "C:\x\src\..\src-dest" stayed a
            // string prefix of "C:\x\src\".
            full = Path.GetFullPath(stripped);
        }
        catch (Exception) when (OperatingSystem.IsWindows() && IsPathTooLong(stripped))
        {
            full = CollapseLexically(stripped);
        }

        full = TrimTrailingSeparator(full);
        if (OperatingSystem.IsWindows())
            full = ExpandShortNames(full);
        return full;
    }

    private static bool IsPathTooLong(string path) => path.Length >= 260;

    private static string StripDevicePrefix(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path[@"\\?\UNC\".Length..];
        if (path.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            return path[4..];
        return path;
    }

    private static string TrimTrailingSeparator(string path)
    {
        if (OperatingSystem.IsWindows())
            return path.Length > 3 ? path.TrimEnd('\\') : path;
        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    private static string CollapseLexically(string absolute)
    {
        var root = Path.GetPathRoot(absolute) ?? "";
        var parts = new List<string>();
        var rest = root.Length < absolute.Length ? absolute[root.Length..] : "";
        foreach (var part in rest.Split('\\', '/'))
        {
            if (part.Length == 0 || part == ".")
                continue;
            if (part == "..")
            {
                if (parts.Count > 0)
                    parts.RemoveAt(parts.Count - 1);
                continue;
            }
            parts.Add(part);
        }

        var combined = root;
        foreach (var part in parts)
            combined = Path.Combine(combined, part);
        return combined.Length == 0 ? absolute : combined;
    }

    private static List<string> Components(string path)
    {
        var root = Path.GetPathRoot(path) ?? "";
        var parts = new List<string>();
        if (root.Length > 0)
        {
            var rootPart = root.TrimEnd('\\', '/');
            parts.Add((rootPart.Length == 0 ? "/" : rootPart).Normalize(NormalizationForm.FormC));
        }

        var rest = root.Length < path.Length ? path[root.Length..] : "";
        foreach (var part in rest.Split('\\', '/'))
        {
            if (part.Length == 0 || part == ".")
                continue;
            if (part == "..")
            {
                if (parts.Count > 1)
                    parts.RemoveAt(parts.Count - 1);
                continue;
            }
            parts.Add(part.Normalize(NormalizationForm.FormC));
        }
        return parts;
    }

    private static string ExpandShortNames(string fullPath)
    {
        var missing = new Stack<string>();
        var current = fullPath;
        while (!PathExists(current))
        {
            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, Comparison))
                return fullPath;
            var name = Path.GetFileName(current);
            if (string.IsNullOrEmpty(name))
                return fullPath;
            missing.Push(name);
            current = parent;
        }

        var expanded = QueryLongPath(current);
        while (missing.Count > 0)
            expanded = Path.Combine(expanded, missing.Pop());
        return expanded;
    }

    private static bool PathExists(string path) => Directory.Exists(path) || File.Exists(path);

    private static string QueryLongPath(string existing)
    {
        var buffer = new char[1024];
        var length = GetLongPathName(existing, buffer, (uint)buffer.Length);
        if (length == 0)
            return existing;
        if (length > buffer.Length)
        {
            buffer = new char[length];
            length = GetLongPathName(existing, buffer, (uint)buffer.Length);
            if (length == 0 || length > buffer.Length)
                return existing;
        }
        return TrimTrailingSeparator(StripDevicePrefix(new string(buffer, 0, (int)length)));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetLongPathNameW")]
    private static extern uint GetLongPathName(string shortPath, char[] longPath, uint cchBuffer);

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
