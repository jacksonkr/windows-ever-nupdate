using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace EverNupdate
{
    /// <summary>The window you get when you double-click the exe: status plus install / uninstall.</summary>
    sealed class MainForm : Form
    {
        readonly Label status = new Label { AutoSize = true, MinimumSize = new Size(440, 60), Margin = new Padding(0, 0, 0, 14) };
        readonly Button install = new Button { AutoSize = true, MinimumSize = new Size(110, 32), Margin = new Padding(0, 0, 8, 0) };
        readonly Button uninstall = new Button { Text = "Uninstall", AutoSize = true, MinimumSize = new Size(110, 32), Margin = new Padding(0, 0, 8, 0) };
        readonly Button check = new Button { Text = "Check for updates now", AutoSize = true, MinimumSize = new Size(170, 32), Margin = new Padding(0, 0, 8, 0) };

        public MainForm()
        {
            Text = App.Name;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(18);

            var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
            var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            buttons.Controls.Add(install);
            buttons.Controls.Add(uninstall);
            buttons.Controls.Add(check);
            layout.Controls.Add(status);
            layout.Controls.Add(buttons);
            Controls.Add(layout);

            install.Click += (s, e) => RunElevated("install --quiet");
            uninstall.Click += (s, e) => RunElevated("uninstall --quiet");
            check.Click += (s, e) => Process.Start(new ProcessStartInfo(App.ExePath, "check-now") { UseShellExecute = false });
            Refresh_();
        }

        void RunElevated(string args)
        {
            Enabled = false;
            try
            {
                if (App.RelaunchElevated(args, wait: true, out int code) && code != 0)
                    MessageBox.Show(this, "That didn't work. See the log in\n" + App.DataDir, App.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                Enabled = true;
                Refresh_();
            }
        }

        void Refresh_()
        {
            bool installed = Installer.IsInstalled;
            bool paused = Pause.IsPaused(out DateTime expiry);
            status.Text =
                (installed ? "Installed. The pause is renewed every day." : "Not installed.") + "\n\n" +
                (paused
                    ? "Windows Update is paused until " + expiry.ToLocalTime().ToString("MMMM d, yyyy") + "."
                    : "Windows Update is not paused.");
            install.Text = installed ? "Reinstall" : "Install";
            uninstall.Enabled = installed;
        }
    }
}
