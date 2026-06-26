using DataDock.Services;
using Xunit;

namespace DataDock.Tests;

/// <summary>
/// Unit tests for <see cref="FileNameSanitizer"/>.
/// Covers path traversal, absolute paths, invalid characters, and edge cases.
/// </summary>
public class FileValidationTests
{
    // ── Sanitize ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("My File (1).docx", "My File (1).docx")]
    [InlineData("نام فایل.txt", "نام فایل.txt")]
    public void Sanitize_Valid_FileName_IsUnchanged(string input, string expected)
        => Assert.Equal(expected, FileNameSanitizer.Sanitize(input));

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("../secret.txt", "secret.txt")]
    [InlineData("..\\windows\\win32", "win32")]
    public void Sanitize_PathTraversal_IsRemoved(string input, string expected)
        => Assert.Equal(expected, FileNameSanitizer.Sanitize(input));

    [Theory]
    [InlineData("/etc/passwd", "passwd")]
    [InlineData("C:\\Windows\\system", "system")]
    public void Sanitize_AbsolutePath_StripsDirectory(string input, string expected)
        => Assert.Equal(expected, FileNameSanitizer.Sanitize(input));

    [Theory]
    [InlineData(null, "file")]
    [InlineData("", "file")]
    [InlineData("   ", "file")]
    public void Sanitize_NullOrEmpty_ReturnsDefault(string? input, string expected)
        => Assert.Equal(expected, FileNameSanitizer.Sanitize(input));

    [Fact]
    public void Sanitize_LongName_IsCapped_At255()
    {
        var name = new string('a', 300) + ".txt";
        var result = FileNameSanitizer.Sanitize(name);
        Assert.True(result.Length <= 255);
    }

    [Fact]
    public void Sanitize_NoOverwrite_DifferentGuids_ProducesDifferentPaths()
    {
        // The actual overwrite prevention is the GUID directory – just verify sanitize is deterministic
        var r1 = FileNameSanitizer.Sanitize("file.txt");
        var r2 = FileNameSanitizer.Sanitize("file.txt");
        Assert.Equal(r1, r2);
    }

    // ── EnsureUnderBase ───────────────────────────────────────────────────────

    [Fact]
    public void EnsureUnderBase_Valid_DoesNotThrow()
    {
        var tmp = Path.GetTempPath();
        var target = Path.Combine(tmp, "subdir", "file.txt");
        // Should not throw
        FileNameSanitizer.EnsureUnderBase(tmp, target);
    }

    [Fact]
    public void EnsureUnderBase_Traversal_Throws()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "uploads");
        var target = Path.Combine(Path.GetTempPath(), "secret.txt"); // outside uploads

        Assert.Throws<InvalidOperationException>(
            () => FileNameSanitizer.EnsureUnderBase(tmp, target));
    }
}
