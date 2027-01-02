namespace BackupTool.App.Services;

/// <summary>
/// Stellt sicher, dass BackupTool nur einmal läuft. Ein zweiter Start aktiviert
/// stattdessen das bereits laufende Fenster.
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    // Testläufe (eigener Ordner) sollen das installierte, laufende Programm nicht stören.
    private static readonly string Suffix = BackupTool.Core.AppPaths.IsOverridden ? "_Test" : "";
    private static readonly string MutexName = @"Local\BackupTool_SingleInstance_Mutex_v1" + Suffix;
    private static readonly string EventName = @"Local\BackupTool_Activate_Event_v1" + Suffix;

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activateEvent;
    private readonly CancellationTokenSource _cts = new();

    private SingleInstanceService(Mutex mutex, EventWaitHandle activateEvent, bool isPrimary)
    {
        _mutex = mutex;
        _activateEvent = activateEvent;
        IsPrimary = isPrimary;
    }

    public bool IsPrimary { get; }

    public static SingleInstanceService TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        return new SingleInstanceService(mutex, activateEvent, createdNew);
    }

    public void SignalExistingInstance()
    {
        try
        {
            _activateEvent.Set();
        }
        catch
        {
            // Ignorieren, falls bestehende Instanz gerade beendet wird.
        }
    }

    public void ListenForActivation(Action onActivate)
    {
        if (!IsPrimary)
        {
            return;
        }

        var token = _cts.Token;
        _ = Task.Run(() =>
        {
            var handles = new[] { _activateEvent, token.WaitHandle };
            while (!token.IsCancellationRequested)
            {
                var signaled = WaitHandle.WaitAny(handles);
                if (signaled == 0)
                {
                    onActivate();
                }
                else
                {
                    break;
                }
            }
        }, CancellationToken.None);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        if (IsPrimary)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
            }
        }
        _mutex.Dispose();
        _activateEvent.Dispose();
    }
}
