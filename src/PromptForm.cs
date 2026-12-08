using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EverNupdate
{
    /// <summary>
    /// The "updates are available" prompt. It stays above every other window and can't be closed,
    /// minimized or dismissed except by choosing one of its two buttons.
    /// </summary>
    sealed class PromptForm : Form
    {
        public bool UpdateChosen { get; private set; }
        bool decided;
        readonly Timer keepOnTop = new Timer { Interval = 500 };

        public PromptForm(IList<UpdateInfo> updates)
        {
            Text = App.Name;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(18);

            var layout = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
            };

            layout.Controls.Add(new Label
            {
                Text = updates.Count == 1 ? "A Windows update is ready to install" : updates.Count + " Windows updates are ready to install",
                Font = new Font(Font.FontFamily, Font.Size + 4F, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 10),
            });

            var list = new ListBox
            {
                Width = 560,
                Height = 22 + Math.Min(Math.Max(updates.Count, 2), 8) * 18,
                IntegralHeight = false,
                HorizontalScrollbar = true,
                SelectionMode = SelectionMode.None,
                Margin = new Padding(0, 0, 0, 10),
            };
            foreach (UpdateInfo update in updates) list.Items.Add(Describe(update));
            layout.Controls.Add(list);

            layout.Controls.Add(new Label
            {
                Text = "Windows will not install these or restart on its own. Updating installs them now and then " +
                       "restarts this PC, so save your work first. Ignoring leaves this PC as it is.",
                AutoSize = true,
                MaximumSize = new Size(560, 0),
                Margin = new Padding(0, 0, 0, 14),
            });

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };
            var ignoreButton = new Button { Text = "Ignore", AutoSize = true, MinimumSize = new Size(110, 32), Margin = new Padding(8, 0, 0, 0) };
            var updateButton = new Button { Text = "Update and restart", AutoSize = true, MinimumSize = new Size(160, 32), Margin = new Padding(8, 0, 0, 0) };
            ignoreButton.Click += (s, e) => Decide(false);
            updateButton.Click += (s, e) => Decide(true);
            buttons.Controls.Add(ignoreButton);
            buttons.Controls.Add(updateButton);
            layout.Controls.Add(buttons);

            Controls.Add(layout);

            // Neither Enter nor Escape picks an answer by accident.
            AcceptButton = null;
            CancelButton = null;

            keepOnTop.Tick += (s, e) =>
            {
                if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                Native.KeepOnTop(Handle);
            };
        }

        static string Describe(UpdateInfo update)
        {
            string size = update.SizeBytes >= 1024 * 1024
                ? "  (" + (update.SizeBytes / (1024.0 * 1024.0)).ToString("0") + " MB)"
                : "";
            return update.Title + size;
        }

        void Decide(bool update)
        {
            UpdateChosen = update;
            decided = true;
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.KeepOnTop(Handle);
            keepOnTop.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 and "Close window" don't count as an answer. Let Windows itself shut down, though.
            if (!decided && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            else keepOnTop.Stop();
            base.OnFormClosing(e);
        }
    }
}
