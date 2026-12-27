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
        CenterOverMainWindow(box);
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
        CenterOverMainWindow(box);
        await box.ShowDialogAsync();
    }

    /// <summary>
    /// WPF-UI zentriert die MessageBox beim Laden immer auf dem Hauptbildschirm.
    /// Dieser später angemeldete Handler setzt sie danach mittig über das Programmfenster.
    /// </summary>
    private static void CenterOverMainWindow(Wpf.Ui.Controls.MessageBox box)
    {
        var owner = System.Windows.Application.Current.MainWindow;
        if (owner is not { IsVisible: true })
        {
            return;
        }

        box.Owner = owner;
        box.Loaded += (_, _) =>
        {
            // Über PointToScreen, damit es auch bei maximiertem Fenster stimmt.
            var middle = owner.PointToScreen(new System.Windows.Point(owner.ActualWidth / 2, owner.ActualHeight / 2));
            if (System.Windows.PresentationSource.FromVisual(owner)?.CompositionTarget is { } target)
            {
                middle = target.TransformFromDevice.Transform(middle);
                box.Left = middle.X - (box.ActualWidth / 2);
                box.Top = middle.Y - (box.ActualHeight / 2);
            }
        };
    }

    private static string? ExistingOrNull(string? directory) =>
        !string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory) ? directory : null;
}
