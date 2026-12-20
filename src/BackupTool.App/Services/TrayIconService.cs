using System.Drawing;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace BackupTool.App.Services;

/// <summary>Verwaltet das Symbol im Windows-Infobereich (Taskleiste) inkl. Kontextmenü.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly Icon? _ownedIcon;

    public TrayIconService(Action onOpen, Action onExit)
    {
        _ownedIcon = LoadAppIcon();

        var menu = new WinForms.ContextMenuStrip();
        var openItem = new WinForms.ToolStripMenuItem("Öffnen");
        openItem.Font = new Font(openItem.Font, System.Drawing.FontStyle.Bold);
        openItem.Click += (_, _) => onOpen();

        var exitItem = new WinForms.ToolStripMenuItem("Beenden");
        exitItem.Click += (_, _) => onExit();

        menu.Items.Add(openItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _ownedIcon ?? SystemIcons.Application,
            Text = "BackupTool",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => onOpen();
    }

    public void UpdateTooltip(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            _notifyIcon.Text = "BackupTool";
            return;
        }
        // Windows NotifyIcon.Text ist auf 127 Zeichen begrenzt.
        _notifyIcon.Text = text.Length <= 127 ? text : string.Concat(text.AsSpan(0, 124), "...");
    }

    private static Icon? LoadAppIcon()
    {
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo?.Stream is { } stream)
            {
                using (stream)
                {
                    return new Icon(stream);
                }
            }
        }
        catch
        {
        }
        return null;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _ownedIcon?.Dispose();
    }
}
