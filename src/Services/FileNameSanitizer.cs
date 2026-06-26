namespace DataDock.Services;

/// <summary>
/// Utilities for sanitising user-supplied file names.
/// Prevents path traversal, absolute paths and dangerous characters.
/// </summary>
public static class FileNameSanitizer
{
    private static readonly char[] InvalidChars =
        Path.GetInvalidFileNameChars()
            .Concat(['/', '\\', ':'])
            .Distinct()
            .ToArray();

    /// <summary>
    /// Returns a safe file name with:
    /// - Directory separators removed
    /// - Path traversal sequences removed
    /// - Invalid characters replaced with '_'
    /// - Length capped at 255 characters
    /// Returns "file" if nothing valid remains.
    /// </summary>
    public static string Sanitize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "file";

        // Strip any directory component
        name = Path.GetFileName(name);

        // Remove path-traversal segments
        name = name.Replace("..", string.Empty)
                   .Replace("/", string.Empty)
                   .Replace("\\", string.Empty);

        // Replace remaining invalid characters
        var chars = name.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(InvalidChars, chars[i]) >= 0)
                chars[i] = '_';
        }

        name = new string(chars).Trim('_', ' ', '.');

        if (name.Length == 0) return "file";
        if (name.Length > 255) name = name[..255];

        return name;
    }

    /// <summary>
    /// Validates that a resolved absolute path stays within the expected base directory.
    /// Throws <see cref="InvalidOperationException"/> if path traversal is detected.
    /// </summary>
    public static void EnsureUnderBase(string basePath, string targetPath)
    {
        var fullBase = Path.GetFullPath(basePath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var fullTarget = Path.GetFullPath(targetPath);

        if (!fullTarget.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Path traversal detected.");
    }
}
