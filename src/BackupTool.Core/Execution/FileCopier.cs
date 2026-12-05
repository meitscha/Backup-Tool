using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BackupTool.Core.Paths;

namespace BackupTool.Core.Execution;

internal enum CopyStatus
{
    Success,
    Cancelled,
    Locked,
    AccessDenied,
    SourceMissing,
    DiskFull,
    TargetUnavailable,
    Failed,
}

internal readonly record struct CopyOutcome(CopyStatus Status, int Win32Error = 0, string? Message = null)
{
    public static CopyOutcome Ok => new(CopyStatus.Success);

    public static CopyOutcome Cancelled => new(CopyStatus.Cancelled);

    /// <summary>Fehler, bei denen der ganze Lauf abgebrochen wird (NAS weg, Ziel voll).</summary>
    public bool IsFatal => Status is CopyStatus.DiskFull or CopyStatus.TargetUnavailable;
}

/// <summary>
/// Kopiert eine einzelne Datei so, dass am Ziel nie eine halbe Datei entsteht:
/// <list type="number">
/// <item>CopyFileEx nach <c>name.ext.~bktmp</c> (mit Fortschritt und Abbruch)</item>
/// <item>bei Erfolg per Rename über die Zieldatei legen</item>
/// <item>bei Fehler/Abbruch die Temp-Datei löschen – die alte Zieldatei bleibt unberührt</item>
/// </list>
/// </summary>
internal sealed class FileCopier
{
    public const string TempSuffix = ".~bktmp";

    /// <summary>Ab dieser Größe ohne Systemcache kopieren.</summary>
    public long NoBufferingThreshold { get; init; } = 256L * 1024 * 1024;

    /// <param name="sourcePath">Absoluter, kanonischer Quellpfad (darf &gt; 260 Zeichen sein).</param>
    /// <param name="targetPath">Absoluter Zielpfad; der Ordner muss existieren.</param>
    /// <param name="expectedLength">Größe laut Scan (für die Wahl des Kopiermodus).</param>
    /// <param name="onBytesCopied">Wird mit der Anzahl neu kopierter Bytes aufgerufen (auf dem kopierenden Thread).</param>
    public CopyOutcome Copy(string sourcePath, string targetPath, long expectedLength, Action<long>? onBytesCopied, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return CopyOutcome.Cancelled;
        }

        var tempPath = targetPath + TempSuffix;
        TryDeleteFile(tempPath);

        var flags = NativeMethods.CopyFileAllowDecryptedDestination;
        if (expectedLength >= NoBufferingThreshold)
        {
            flags |= NativeMethods.CopyFileNoBuffering;
        }

        var context = new ProgressContext(onBytesCopied, cancellationToken);
        var handle = GCHandle.Alloc(context);
        bool ok;
        int error;
        try
        {
            unsafe
            {
                ok = NativeMethods.CopyFileEx(
                    LongPath.AddPrefixToFullPath(sourcePath),
                    LongPath.AddPrefixToFullPath(tempPath),
                    &OnProgress,
                    GCHandle.ToIntPtr(handle),
                    null,
                    flags);
            }
            error = ok ? 0 : Marshal.GetLastPInvokeError();
        }
        finally
        {
            handle.Free();
        }

        if (!ok)
        {
            TryDeleteFile(tempPath);
            return Classify(error, sourcePath, null, cancellationToken);
        }

        try
        {
            ClearReadOnly(targetPath);
            File.Move(tempPath, targetPath, overwrite: true);
            return CopyOutcome.Ok;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(tempPath);
            return Classify(Win32Errors.FromException(ex), sourcePath, ex.Message, CancellationToken.None);
        }
    }

    private static CopyOutcome Classify(int error, string sourcePath, string? message, CancellationToken cancellationToken)
    {
        string Text() => message ?? new Win32Exception(error).Message;

        if (error == Win32Errors.RequestAborted || cancellationToken.IsCancellationRequested)
        {
            return CopyOutcome.Cancelled;
        }
        if (Win32Errors.IsLocked(error))
        {
            return new CopyOutcome(CopyStatus.Locked, error, Text());
        }
        if (error is Win32Errors.FileNotFound or Win32Errors.PathNotFound && !File.Exists(sourcePath))
        {
            return new CopyOutcome(CopyStatus.SourceMissing, error, Text());
        }
        if (error == Win32Errors.AccessDenied)
        {
            return new CopyOutcome(CopyStatus.AccessDenied, error, Text());
        }
        if (Win32Errors.IsDiskFull(error))
        {
            return new CopyOutcome(CopyStatus.DiskFull, error, Text());
        }
        if (Win32Errors.IsNetworkError(error))
        {
            return new CopyOutcome(CopyStatus.TargetUnavailable, error, Text());
        }
        return new CopyOutcome(CopyStatus.Failed, error, Text());
    }

    /// <summary>Schreibgeschützte Zieldateien könnten sonst nicht ersetzt werden.</summary>
    private static void ClearReadOnly(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Datei existiert nicht (Normalfall bei neuen Dateien) – oder der Fehler zeigt sich gleich beim Move.
        }
    }

    internal static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Wird beim nächsten Lauf als Temp-Datei erkannt und erneut entfernt.
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint OnProgress(
        long totalFileSize,
        long totalBytesTransferred,
        long streamSize,
        long streamBytesTransferred,
        uint streamNumber,
        uint callbackReason,
        nint sourceFile,
        nint destinationFile,
        nint data)
    {
        try
        {
            if (GCHandle.FromIntPtr(data).Target is not ProgressContext context)
            {
                return NativeMethods.ProgressContinue;
            }

            var delta = totalBytesTransferred - context.Reported;
            if (delta > 0)
            {
                context.Reported = totalBytesTransferred;
                context.OnBytes?.Invoke(delta);
            }

            return context.Token.IsCancellationRequested ? NativeMethods.ProgressCancel : NativeMethods.ProgressContinue;
        }
#pragma warning disable CA1031 // Exceptions dürfen nicht in nativen Code zurücklaufen
        catch
        {
            return NativeMethods.ProgressContinue;
        }
#pragma warning restore CA1031
    }

    private sealed class ProgressContext(Action<long>? onBytes, CancellationToken token)
    {
        public Action<long>? OnBytes { get; } = onBytes;

        public CancellationToken Token { get; } = token;

        public long Reported { get; set; }
    }
}
