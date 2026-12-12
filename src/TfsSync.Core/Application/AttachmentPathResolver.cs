namespace TfsSync.Core.Application;

/// <summary>
/// Describes the outcome of resolving an attachment path.
/// </summary>
/// <param name="FullPath">The absolute file path when resolution succeeds.</param>
/// <param name="ErrorCode">The validation code when resolution fails.</param>
/// <param name="ErrorMessage">The human-readable failure description.</param>
public sealed record AttachmentPathResolution(string? FullPath, string? ErrorCode, string? ErrorMessage)
{
    /// <summary>
    /// Gets a value indicating whether the path resolved to a readable file.
    /// </summary>
    public bool IsSuccess => FullPath is not null && ErrorCode is null;
}

/// <summary>
/// Resolves attachment paths against the manifest directory and enforces the local file sandbox.
/// </summary>
public static class AttachmentPathResolver
{
    private const int MaxLinkHops = 16;

    /// <summary>
    /// Resolves <paramref name="rawPath"/> to a readable file inside <paramref name="manifestDirectory"/>.
    /// </summary>
    /// <param name="manifestDirectory">The manifest directory that bounds every attachment path.</param>
    /// <param name="rawPath">The declared path; it must be relative and must not escape the sandbox.</param>
    /// <param name="baseDirectory">An optional directory (inside the sandbox) that relative paths start from.</param>
    /// <returns>A successful absolute path, or a failure carrying a validation code and message.</returns>
    /// <exception cref="ArgumentException"><paramref name="manifestDirectory"/> is blank.</exception>
    public static AttachmentPathResolution Resolve(
        string manifestDirectory,
        string rawPath,
        string? baseDirectory = null) =>
        Resolve(manifestDirectory, rawPath, baseDirectory, ResolveLinkTarget);

    internal static AttachmentPathResolution Resolve(
        string manifestDirectory,
        string rawPath,
        string? baseDirectory,
        Func<string, string?> resolveLinkTarget)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestDirectory);
        ArgumentNullException.ThrowIfNull(resolveLinkTarget);

        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return OutOfBounds("Attachment paths must not be empty.");
        }

        string path = rawPath.Trim();
        if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            || Path.IsPathRooted(path)
            || path[0] is '/' or '\\'
            || HasWindowsDrivePrefix(path))
        {
            return OutOfBounds($"Attachment path '{path}' must be relative to the manifest directory.");
        }

        string manifestRoot = Path.GetFullPath(manifestDirectory);
        if (!manifestRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            manifestRoot += Path.DirectorySeparatorChar;
        }

        string effectiveBase = string.IsNullOrWhiteSpace(baseDirectory) ? manifestDirectory : baseDirectory;
        string candidate;
        try
        {
            candidate = Path.GetFullPath(Path.Combine(effectiveBase, path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return OutOfBounds($"Attachment path '{path}' is not a valid relative path.");
        }

        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!candidate.StartsWith(manifestRoot, comparison))
        {
            return OutOfBounds(
                $"Attachment path '{path}' escapes the manifest directory.");
        }

        try
        {
            if (!File.Exists(candidate))
            {
                return FileNotFound(path);
            }

            string realRoot = ResolveRealPath(manifestRoot, resolveLinkTarget);
            if (!realRoot.EndsWith(Path.DirectorySeparatorChar))
            {
                realRoot += Path.DirectorySeparatorChar;
            }

            if (!ResolveRealPath(candidate, resolveLinkTarget).StartsWith(realRoot, comparison))
            {
                return OutOfBounds(
                    $"Attachment path '{path}' escapes the manifest directory via a symbolic link.");
            }

            using FileStream stream = File.OpenRead(candidate);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileNotFound(path);
        }

        return new AttachmentPathResolution(candidate, null, null);
    }

    private static string? ResolveLinkTarget(string path)
    {
        try
        {
            FileSystemInfo? target = null;
            if (Directory.Exists(path))
            {
                target = Directory.ResolveLinkTarget(path, returnFinalTarget: true);
            }
            else if (File.Exists(path))
            {
                target = File.ResolveLinkTarget(path, returnFinalTarget: true);
            }

            return target?.FullName;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Real-path resolution must walk every segment: File.ResolveLinkTarget only inspects the final
    // segment, so a symlinked or junction ancestor directory would otherwise stay undetected.
    private static string ResolveRealPath(string path, Func<string, string?> resolveLinkTarget)
    {
        string current = Path.GetFullPath(path);
        for (int hop = 0; hop < MaxLinkHops; hop++)
        {
            (string resolved, bool replaced) = ResolveFirstLink(current, resolveLinkTarget);
            if (!replaced)
            {
                return current;
            }

            current = resolved;
        }

        return current;
    }

    private static (string Path, bool Replaced) ResolveFirstLink(
        string path,
        Func<string, string?> resolveLinkTarget)
    {
        string? root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root))
        {
            return (path, false);
        }

        string combined = root;
        string[] segments = path[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index < segments.Length; index++)
        {
            combined = Path.Combine(combined, segments[index]);
            string? target = resolveLinkTarget(combined);
            if (string.IsNullOrEmpty(target))
            {
                continue;
            }

            string resolvedTarget = Path.IsPathRooted(target)
                ? target
                : Path.Combine(Path.GetDirectoryName(combined) ?? combined, target);
            string[] remaining = segments[(index + 1)..];
            string resolved = remaining.Length == 0
                ? resolvedTarget
                : Path.Combine(resolvedTarget, Path.Combine(remaining));
            return (Path.GetFullPath(resolved), true);
        }

        return (path, false);
    }

    private static bool HasWindowsDrivePrefix(string path) =>
        path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';

    private static AttachmentPathResolution OutOfBounds(string message) =>
        new(null, ValidationCodes.AttachmentPathOutOfBounds, message);

    private static AttachmentPathResolution FileNotFound(string path) =>
        new(
            null,
            ValidationCodes.AttachmentFileNotFound,
            $"Attachment file '{path}' does not exist or cannot be read.");
}
