using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using BackupTool.App.ViewModels;
using Wpf.Ui.Controls;

namespace BackupTool.App;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private bool _closeAfterRun;
    private bool _exitRequested;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();


        viewModel.LogAppended += (_, _) => ScrollLogToEnd();
        viewModel.ShutdownCountdownStarted += (_, _) => RestoreFromTray();
        viewModel.RunFinished += (_, _) =>
        {
            if (_closeAfterRun)
            {
                Close();
            }
        };
    }

    private void ScrollLogToEnd()
    {
        if (!_viewModel.AutoScroll || LogList.Items.Count == 0)
        {
            return;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            // Letzter sichtbarer Eintrag (beim Filtern nicht unbedingt der letzte im Protokoll).
            if (LogList.Items.Count > 0)
            {
                LogList.ScrollIntoView(LogList.Items[^1]);
            }
        });
    }

    /// <summary>Stellt das Fenster aus dem Infobereich (Taskleiste) wieder her.</summary>
    public void RestoreFromTray()
    {
        if (!IsVisible)
        {
            Show();
        }
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        Focus();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && _viewModel.MinimizeToTray)
        {
            Hide();
        }
    }

    /// <summary>Beendet das Programm wirklich (Infobereich → Beenden); das X legt das Fenster nur ab.</summary>
    public void ExitApplication()
    {
        AllowClose();
        Close();
    }

    /// <summary>Ab jetzt schließt das Fenster wirklich, z. B. beim Abmelden oder Herunterfahren von Windows.</summary>
    public void AllowClose() => _exitRequested = true;

    /// <summary>
    /// Das X verhält sich wie Minimieren, ein laufendes Backup läuft weiter.
    /// Beim echten Beenden während eines Laufs: erst sauber abbrechen, dann schließen.
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exitRequested)
        {
            e.Cancel = true;
            // Erst nach dem Schließvorgang, sonst darf WPF das Fenster nicht ausblenden.
            Dispatcher.BeginInvoke(() =>
            {
                if (!_exitRequested)
                {
                    WindowState = WindowState.Minimized;
                }
            });
            return;
        }
        if (_viewModel.IsRunning)
        {
            e.Cancel = true;
            _closeAfterRun = true;
            if (_viewModel.CancelCommand.CanExecute(null))
            {
                _viewModel.CancelCommand.Execute(null);
            }
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _exitRequested = true;
        _viewModel.Dispose();
        base.OnClosed(e);
    }

    // ------------------------------------------------------------------ Karten ein-/ausklappen

    /// <summary>Eingeklappte Karten geben ihren Platz frei, damit die anderen mehr Höhe bekommen.</summary>
    private void FoldHeader_Changed(object sender, RoutedEventArgs e)
    {
        // Kann schon während des Ladens feuern, bevor beide Überschriften existieren.
        if (SourcesToggle is null || ExclusionsToggle is null)
        {
            return;
        }

        SetRow(SourcesRow, SourcesToggle.IsChecked == true, 120);
        SetRow(ExclusionsRow, ExclusionsToggle.IsChecked == true, 110);

        static void SetRow(System.Windows.Controls.RowDefinition row, bool expanded, double minHeight)
        {
            row.Height = expanded ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            row.MinHeight = expanded ? minHeight : 0;
        }
    }

    // ------------------------------------------------------------------ Drag & Drop, Entf-Taste

    private void PathList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = _viewModel.IsIdle && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void SourcesList_Drop(object sender, DragEventArgs e)
    {
        if (_viewModel.IsIdle && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            _viewModel.AddSources(paths);
        }
    }

    private void ExclusionsList_Drop(object sender, DragEventArgs e)
    {
        if (_viewModel.IsIdle && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            _viewModel.AddExclusions(paths);
        }
    }

    private void SourcesList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && _viewModel.RemoveSourceCommand.CanExecute(null))
        {
            _viewModel.RemoveSourceCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ExclusionsList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && _viewModel.RemoveExclusionCommand.CanExecute(null))
        {
            _viewModel.RemoveExclusionCommand.Execute(null);
            e.Handled = true;
        }
    }
}
