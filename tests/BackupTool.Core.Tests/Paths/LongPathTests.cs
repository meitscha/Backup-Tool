using System.Runtime.InteropServices;
using BackupTool.Core.Paths;

namespace BackupTool.Core.Tests.Paths;

public partial class LongPathTests
{
    [Theory]
    [InlineData(@"C:\Users\Max", @"\\?\C:\Users\Max")]
    [InlineData(@"C:\", @"\\?\C:\")]
    [InlineData(@"C:\a\..\b\", @"\\?\C:\b")]
    [InlineData(@"\\nas\share\dir", @"\\?\UNC\nas\share\dir")]
    [InlineData(@"\\?\C:\Users", @"\\?\C:\Users")]
    [InlineData(@"\\?\UNC\nas\share", @"\\?\UNC\nas\share")]
    public void AddPrefix(string input, string expected)
    {
        Assert.Equal(expected, LongPath.AddPrefix(input));
    }

    [Theory]
    [InlineData(@"\\?\C:\Users", @"C:\Users")]
    [InlineData(@"\\?\UNC\nas\share\x", @"\\nas\share\x")]
    [InlineData(@"\\?\unc\nas\share", @"\\nas\share")]
    [InlineData(@"C:\Users", @"C:\Users")]
    [InlineData(@"\\nas\share", @"\\nas\share")]
    [InlineData(@"\\?\Volume{1}\x", @"\\?\Volume{1}\x")]
    public void RemovePrefix(string input, string expected)
    {
        Assert.Equal(expected, LongPath.RemovePrefix(input));
    }

    [Fact]
    public void RoundTrip()
    {
        foreach (var path in new[] { @"C:\a\b", @"\\nas\share\a" })
        {
            Assert.Equal(path, LongPath.RemovePrefix(LongPath.AddPrefix(path)));
        }
    }

    /// <summary>
    /// Echter Dateisystem-Test: Datei in einem Pfad mit > 260 Zeichen anlegen
    /// und lesen, einmal über .NET-APIs, einmal über Win32 mit \\?\-Präfix.
    /// </summary>
    [Fact]
    public void FileSystem_HandlesPathsLongerThan260()
    {
        var root = Path.Combine(Path.GetTempPath(), "BackupToolTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var deepDir = Path.Combine(root, Path.Combine(Enumerable.Repeat("Ordner_mit_langem_Namen_0123456789", 10).ToArray()));
            var file = Path.Combine(deepDir, "datei.txt");
            Assert.True(file.Length > 260, $"Testpfad zu kurz: {file.Length}");

            Directory.CreateDirectory(deepDir);
            File.WriteAllText(file, "Hallo");
            Assert.Equal("Hallo", File.ReadAllText(file));

            // Win32 mit Präfix (so wird später CopyFileEx aufgerufen)
            var attributes = NativeMethods.GetFileAttributesW(LongPath.AddPrefix(file));
            Assert.NotEqual(NativeMethods.InvalidFileAttributes, attributes);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static partial class NativeMethods
    {
        public const uint InvalidFileAttributes = 0xFFFFFFFF;

        [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        public static partial uint GetFileAttributesW(string lpFileName);
    }
}
