using Microsoft.Win32;

namespace BackupTool.App.Services;

public interface IDialogService
{
    IReadOnlyList<string> PickFolders(string title, string? initialDirectory, bool multiselect);

    IReadOnlyList<string> PickFiles(string title, string? initialDirectory);
}

/// <summary>Native Windows-Dialoge (unterstützen auch Netzwerkpfade und lange Pfade).</summary>
internal sealed class DialogService : IDialogService
{
    public IReadOnlyList<string> PickFolders(string title, string? initialDirectory, bool multiselect)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = multiselect,
            InitialDirectory = ExistingOrNull(initialDirectory),
        };
        return dialog.ShowDialog() == true ? dialog.FolderNames : [];
    }

    public IReadOnlyList<string> PickFiles(string title, string? initialDirectory)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Multiselect = true,
            CheckFileExists = true,
            InitialDirectory = ExistingOrNull(initialDirectory),
        };
        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    private static string? ExistingOrNull(string? directory) =>
        !string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory) ? directory : null;
}
