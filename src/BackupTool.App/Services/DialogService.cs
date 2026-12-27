using Microsoft.Win32;

namespace BackupTool.App.Services;

public interface IDialogService
{
    IReadOnlyList<string> PickFolders(string title, string? initialDirectory, bool multiselect);

    IReadOnlyList<string> PickFiles(string title, string? initialDirectory);

    string? PickSaveTextFile(string title, string? initialDirectory, string fileName);

    /// <summary>Rückfrage mit Bestätigen/Abbrechen; true nur bei ausdrücklicher Bestätigung.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Abbrechen");

    /// <summary>Reine Meldung mit „OK“.</summary>
    Task ShowMessageAsync(string title, string message);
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

    public string? PickSaveTextFile(string title, string? initialDirectory, string fileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = fileName,
            DefaultExt = ".txt",
            Filter = "Textdatei (*.txt)|*.txt",
            InitialDirectory = ExistingOrNull(initialDirectory),
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Abbrechen")
    {
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = title,
            Content = message,
            PrimaryButtonText = confirmText,
            CloseButtonText = cancelText,
        };
        return await box.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    public async Task ShowMessageAsync(string title, string message)
    {
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = title,
            Content = message,
            CloseButtonText = "OK",
        };
        await box.ShowDialogAsync();
    }

    private static string? ExistingOrNull(string? directory) =>
        !string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory) ? directory : null;
}
