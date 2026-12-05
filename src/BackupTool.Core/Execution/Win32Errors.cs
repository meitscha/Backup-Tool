namespace BackupTool.Core.Execution;

/// <summary>Relevante Win32-Fehlercodes und ihre Einordnung.</summary>
internal static class Win32Errors
{
    public const int FileNotFound = 2;
    public const int PathNotFound = 3;
    public const int AccessDenied = 5;
    public const int SharingViolation = 32;
    public const int LockViolation = 33;
    public const int HandleDiskFull = 39;
    public const int DiskFull = 112;
    public const int RequestAborted = 1235;

    /// <summary>Netzwerk-/Verbindungsfehler: Weitermachen ist sinnlos, der Lauf wird abgebrochen.</summary>
    private static readonly HashSet<int> NetworkErrors =
    [
        51,   // ERROR_REM_NOT_LIST
        53,   // ERROR_BAD_NETPATH
        54,   // ERROR_NETWORK_BUSY
        59,   // ERROR_UNEXP_NET_ERR
        64,   // ERROR_NETNAME_DELETED
        67,   // ERROR_BAD_NET_NAME
        121,  // ERROR_SEM_TIMEOUT
        1130, // ERROR_NOT_ENOUGH_SERVER_MEMORY
        1222, // ERROR_NO_NETWORK
        1231, // ERROR_NETWORK_UNREACHABLE
        1232, // ERROR_HOST_UNREACHABLE
        2250, // ERROR_NOT_CONNECTED
    ];

    public static bool IsNetworkError(int code) => NetworkErrors.Contains(code);

    public static bool IsDiskFull(int code) => code is DiskFull or HandleDiskFull;

    public static bool IsFatal(int code) => IsNetworkError(code) || IsDiskFull(code);

    public static bool IsLocked(int code) => code is SharingViolation or LockViolation;

    /// <summary>Win32-Code aus einer .NET-Exception (HRESULT 0x8007xxxx).</summary>
    public static int FromException(Exception ex)
    {
        if (ex is UnauthorizedAccessException)
        {
            return AccessDenied;
        }
        var hr = ex.HResult;
        return (hr & 0xFFFF0000) == 0x80070000 ? hr & 0xFFFF : hr;
    }
}
