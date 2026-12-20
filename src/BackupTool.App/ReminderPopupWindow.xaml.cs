using System.Windows;
using Wpf.Ui.Controls;

namespace BackupTool.App;

public enum ReminderAction
{
    Dismiss,
    Snooze,
    BackupNow,
}

public partial class ReminderPopupWindow : FluentWindow
{
    public ReminderPopupWindow(int daysSinceBackup, string statusLine)
    {
        InitializeComponent();
        HeadlineText.Text = $"Hallo, dein letztes Backup ist {daysSinceBackup} Tage her. Willst du ein neues Backup durchführen?";
        StatusText.Text = statusLine;
        Loaded += (_, _) => PositionBottomRight();
    }

    public ReminderAction SelectedAction { get; private set; } = ReminderAction.Dismiss;

    private void PositionBottomRight()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 16;
        Top = area.Bottom - ActualHeight - 16;
    }

    private void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = ReminderAction.BackupNow;
        Close();
    }

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = ReminderAction.Snooze;
        Close();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = ReminderAction.Dismiss;
        Close();
    }
}
