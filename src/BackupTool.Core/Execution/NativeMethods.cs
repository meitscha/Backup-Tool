using System.Runtime.InteropServices;

namespace BackupTool.Core.Execution;

internal static unsafe partial class NativeMethods
{
    /// <summary>EFS-verschlüsselte Dateien unverschlüsselt aufs NAS kopieren statt mit Fehler abzubrechen.</summary>
    public const uint CopyFileAllowDecryptedDestination = 0x00000008;

    /// <summary>Ohne Systemcache kopieren – schneller und schonender bei großen Dateien.</summary>
    public const uint CopyFileNoBuffering = 0x00001000;

    public const uint ProgressContinue = 0;
    public const uint ProgressCancel = 1;

    /// <summary>
    /// CopyFileExW: kopiert inkl. Zeitstempel und Attribute, mit Fortschritts-Callback.
    /// Der Callback ist ein Funktionszeiger (LPPROGRESS_ROUTINE), kein Delegate.
    /// </summary>
    [LibraryImport("kernel32.dll", EntryPoint = "CopyFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CopyFileEx(
        string lpExistingFileName,
        string lpNewFileName,
        delegate* unmanaged[Stdcall]<long, long, long, long, uint, uint, nint, nint, nint, uint> lpProgressRoutine,
        nint lpData,
        int* pbCancel,
        uint dwCopyFlags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetDiskFreeSpaceEx(
        string lpDirectoryName,
        out ulong lpFreeBytesAvailableToCaller,
        out ulong lpTotalNumberOfBytes,
        out ulong lpTotalNumberOfFreeBytes);
}
