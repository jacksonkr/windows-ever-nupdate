using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace EverNupdate
{
    /// <summary>A small "Checking for updates…" window shown while the search runs (it takes a while).</summary>
    sealed class BusyForm : Form
    {
        public List<UpdateInfo> Result { get; private set; }
        public Exception Error { get; private set; }
        bool finished;

        public BusyForm()
        {
            Text = App.Name;
            Icon = AppIcon.Large;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(18);

            var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
            layout.Controls.Add(new Label { Text = "Checking for Windows updates…", AutoSize = true, Margin = new Padding(0, 0, 0, 10) });
            layout.Controls.Add(new ProgressBar { Style = ProgressBarStyle.Marquee, Width = 320, Height = 16, Margin = new Padding(0) });
            Controls.Add(layout);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var worker = new Thread(() =>
            {
                try { Result = Updates.Search(); }
                catch (Exception ex) { Error = ex; }
                finished = true;
                try { BeginInvoke((Action)Close); } catch { }
            })
            { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!finished && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
