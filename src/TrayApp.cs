using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace EverNupdate
{
    /// <summary>
    /// The icon in the notification area (next to the clock). Its menu shows the bypassed updates,
    /// installs them, runs a check, and opens the pause schedule. Runs as the signed-in user, not elevated.
    /// </summary>
    sealed class TrayApp : ApplicationContext
    {
        readonly NotifyIcon icon;
        readonly ToolStripMenuItem statusItem = new ToolStripMenuItem { Enabled = false };
        readonly Timer refresh = new Timer { Interval = 60 * 1000 };   // picks up a finished check within a minute
        MainForm settings;

        public TrayApp()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("See bypassed updates…", null, (s, e) => Start("bypassed"));
            menu.Items.Add("Install all bypassed updates…", null, (s, e) => InstallAll());
            menu.Items.Add("Check for Windows updates", null, (s, e) => Start("check-now"));
            menu.Items.Add("Pause schedule and settings…", null, (s, e) => ShowSettings());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Hide this icon", null, (s, e) => ExitThread());
            menu.Opening += (s, e) => RefreshStatus();

            icon = new NotifyIcon
            {
                Icon = AppIcon.Create(SystemInformation.SmallIconSize.Width),
                ContextMenuStrip = menu,
                Visible = true,
            };
            icon.DoubleClick += (s, e) => ShowSettings();

            refresh.Tick += (s, e) => RefreshStatus();
            refresh.Start();
            RefreshStatus();
        }

        void RefreshStatus()
        {
            bool paused = Pause.IsPaused(out DateTime expiry);
            string until = paused ? expiry.ToLocalTime().ToString("MMM d") : null;
            statusItem.Text = paused ? "Updates paused until " + until : "Updates are NOT paused";
            // Kept short: the whole tooltip must fit in 63 characters.
            string tip = App.Name + "\n" + CountText(Updates.LastCount()) + "\n" + (paused ? "Paused until " + until : "Updates are NOT paused");
            icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;   // Windows limits the tooltip length
        }

        static string CountText(int count) =>
            count < 0 ? "Not checked yet"
            : count == 0 ? "No current updates"
            : count == 1 ? "1 current update"
            : count + " current updates";

        void ShowSettings()
        {
            if (settings == null || settings.IsDisposed) settings = new MainForm();
            settings.Show();
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Activate();
        }

        void InstallAll()
        {
            DialogResult answer = MessageBox.Show(
                "Install every update that has been bypassed, then restart this PC?\n\nSave your work first.",
                App.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer == DialogResult.Yes) Start("update");
        }

        static void Start(string arguments)
        {
            try
            {
                Process.Start(new ProcessStartInfo(App.ExePath, arguments) { UseShellExecute = false });
            }
            catch (Exception ex)
            {
                App.Log("Could not start '" + arguments + "': " + ex.Message);
            }
        }

        protected override void ExitThreadCore()
        {
            icon.Visible = false;
            icon.Dispose();
            refresh.Dispose();
            base.ExitThreadCore();
        }
    }
}
