using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace EverNupdate
{
    /// <summary>Installs the updates, then counts down to the restart.</summary>
    sealed class ProgressForm : Form
    {
        const int RestartDelaySeconds = 60;

        readonly Label status = new Label { AutoSize = true, MaximumSize = new Size(520, 0), MinimumSize = new Size(520, 40), Margin = new Padding(0, 0, 0, 10) };
        readonly ProgressBar bar = new ProgressBar { Width = 520, Height = 18, Style = ProgressBarStyle.Marquee, Margin = new Padding(0, 0, 0, 14) };
        readonly Button primary = new Button { AutoSize = true, MinimumSize = new Size(130, 32), Visible = false, Margin = new Padding(8, 0, 0, 0) };
        readonly Button secondary = new Button { AutoSize = true, MinimumSize = new Size(110, 32), Visible = false, Margin = new Padding(8, 0, 0, 0) };
        readonly System.Windows.Forms.Timer keepOnTop = new System.Windows.Forms.Timer { Interval = 500 };
        readonly System.Windows.Forms.Timer countdown = new System.Windows.Forms.Timer { Interval = 1000 };
        int secondsLeft = RestartDelaySeconds;
        bool working = true;

        public ProgressForm()
        {
            Text = App.Name;
            Icon = AppIcon.Large;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(18);

            var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0) };
            buttons.Controls.Add(secondary);
            buttons.Controls.Add(primary);
            status.Text = "Preparing…";
            layout.Controls.Add(status);
            layout.Controls.Add(bar);
            layout.Controls.Add(buttons);
            Controls.Add(layout);

            keepOnTop.Tick += (s, e) => Native.KeepOnTop(Handle);
            countdown.Tick += (s, e) => Tick();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            keepOnTop.Start();
            var worker = new Thread(Work) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        void Work()
        {
            try
            {
                InstallOutcome outcome = Updates.InstallAll((text, done, total) => BeginInvoke((Action)(() => Report(text, done, total))));
                BeginInvoke((Action)(() => Finished(outcome)));
            }
            catch (Exception ex)
            {
                App.Log("Update run failed: " + ex);
                BeginInvoke((Action)(() => ShowResult("Updating failed:\n\n" + ex.Message.Trim())));
            }
        }

        void Report(string text, int done, int total)
        {
            status.Text = total > 0 ? text + "\n(" + Math.Min(done + 1, total) + " of " + total + ")" : text;
            if (total > 0)
            {
                bar.Style = ProgressBarStyle.Continuous;
                bar.Maximum = total;
                bar.Value = Math.Min(done, total);
            }
        }

        void Finished(InstallOutcome outcome)
        {
            string summary = outcome.Total == 0
                ? "No updates were found to install."
                : outcome.Succeeded + " of " + outcome.Total + " update(s) installed.";
            if (outcome.Errors.Count > 0) summary += "\n\nNot installed:\n• " + string.Join("\n• ", outcome.Errors);

            if (!outcome.RebootRequired)
            {
                ShowResult(summary + (outcome.Succeeded > 0 ? "\n\nNo restart is needed." : ""));
                return;
            }

            working = false;
            bar.Visible = false;
            restartSummary = summary;
            primary.Text = "Restart now";
            primary.Visible = true;
            primary.Click += (s, e) => Restart();
            secondary.Text = "Not now";
            secondary.Visible = true;
            secondary.Click += (s, e) => { countdown.Stop(); Close(); };
            Tick();
            countdown.Start();
        }

        string restartSummary = "";

        void Tick()
        {
            if (secondsLeft <= 0)
            {
                Restart();
                return;
            }
            status.Text = restartSummary + "\n\nRestarting in " + secondsLeft + " seconds. Save your work now.";
            secondsLeft--;
        }

        void Restart()
        {
            countdown.Stop();
            App.Log("Restarting to finish updates");
            Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });
            Close();
        }

        void ShowResult(string text)
        {
            working = false;
            bar.Visible = false;
            status.Text = text;
            primary.Text = "Close";
            primary.Visible = true;
            primary.Click += (s, e) => Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (working && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
