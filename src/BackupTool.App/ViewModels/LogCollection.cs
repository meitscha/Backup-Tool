using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using BackupTool.Core.Backup;

namespace BackupTool.App.ViewModels;

/// <summary>
/// Log-Liste mit Obergrenze. Ältere Einträge werden blockweise entfernt
/// (eine Reset-Benachrichtigung statt tausender einzelner).
/// </summary>
public sealed class LogCollection : ObservableCollection<LogEntry>
{
    public LogCollection(int maxEntries, int trimBlock)
    {
        MaxEntries = maxEntries;
        TrimBlock = trimBlock;
    }

    public int MaxEntries { get; }

    public int TrimBlock { get; }

    /// <summary>Fügt hinzu und kürzt bei Bedarf. Liefert true, wenn gekürzt (Reset) wurde.</summary>
    public bool AddRange(IReadOnlyList<LogEntry> entries)
    {
        foreach (var entry in entries)
        {
            Add(entry);
        }

        if (Count <= MaxEntries + TrimBlock)
        {
            return false;
        }

        var removeCount = Count - MaxEntries;
        var list = (List<LogEntry>)Items;
        list.RemoveRange(0, removeCount);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        return true;
    }
}
