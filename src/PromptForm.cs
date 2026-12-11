using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace EverNupdate
{
    /// <summary>
    /// The "updates are available" prompt. It stays above every other window and can't be closed,
    /// minimized or dismissed except by choosing one of its two buttons. Each update has an arrow
    /// that opens an explanation of why you'd want to install it.
    /// </summary>
    sealed class PromptForm : Form
    {
        const int ListWidth = 580;
        const int MaxListHeight = 340;
        const string Collapsed = "▶", Expanded = "▼";

        public bool UpdateChosen { get; private set; }
        bool decided;
        readonly bool review;
        readonly Timer keepOnTop = new Timer { Interval = 500 };
        readonly Panel listPanel;
        readonly TableLayoutPanel rows;

        /// <param name="review">
        /// True for the "See bypassed updates" window: an ordinary window that can be closed,
        /// instead of the must-answer prompt.
        /// </param>
        /// <param name="note">Optional line under the heading.</param>
        public PromptForm(IList<UpdateInfo> updates, bool review = false, string note = null)
        {
            this.review = review;
            Text = App.Name;
            Icon = AppIcon.Large;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = review;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = !review;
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
                Text = review
                    ? (updates.Count == 1 ? "1 Windows update has been bypassed" : updates.Count + " Windows updates have been bypassed")
                    : (updates.Count == 1 ? "A Windows update is ready to install" : updates.Count + " Windows updates are ready to install"),
                Font = new Font(Font.FontFamily, Font.Size + 4F, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 4),
            });
            layout.Controls.Add(new Label
            {
                Text = (note != null ? note + " " : "") + "Select an update to see why you'd want it.",
                ForeColor = SystemColors.GrayText,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 10),
            });

            listPanel = new Panel
            {
                Width = ListWidth,
                Height = 60,
                AutoScroll = true,
                BackColor = SystemColors.Window,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 10),
            };
            rows = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Location = new Point(0, 0),
                BackColor = SystemColors.Window,
            };
            foreach (UpdateInfo update in updates) AddRow(update, startOpen: updates.Count == 1);
            listPanel.Controls.Add(rows);
            layout.Controls.Add(listPanel);

            layout.Controls.Add(new Label
            {
                Text = review
                    ? "These are waiting because Windows Update is paused. Installing them restarts this PC when " +
                      "they are done, so save your work first."
                    : "Windows will not install these or restart on its own. Updating installs them now and then " +
                      "restarts this PC, so save your work first. Ignoring leaves this PC as it is.",
                AutoSize = true,
                MaximumSize = new Size(ListWidth, 0),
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
            var ignoreButton = new Button { Text = review ? "Close" : "Ignore", AutoSize = true, MinimumSize = new Size(110, 32), Margin = new Padding(8, 0, 0, 0) };
            var updateButton = new Button { Text = review ? "Install all and restart" : "Update and restart", AutoSize = true, MinimumSize = new Size(160, 32), Margin = new Padding(8, 0, 0, 0) };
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

        /// <summary>One update: a clickable header line and, under it, the details it opens.</summary>
        void AddRow(UpdateInfo update, bool startOpen)
        {
            int rowWidth = ListWidth - SystemInformation.VerticalScrollBarWidth - 8;

            var header = new Button
            {
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Width = rowWidth,
                Height = 30,
                Margin = new Padding(2, 2, 2, 0),
                BackColor = SystemColors.Window,
                Cursor = Cursors.Hand,
                AccessibleName = update.Title + ", details",
            };
            header.FlatAppearance.BorderSize = 0;
            header.FlatAppearance.MouseOverBackColor = SystemColors.ControlLight;

            var details = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(30, 2, 2, 10),
                Visible = startOpen,
                BackColor = SystemColors.Window,
            };
            int textWidth = rowWidth - 40;
            details.Controls.Add(new Label
            {
                Text = "Why install it: " + update.Why,
                AutoSize = true,
                MaximumSize = new Size(textWidth, 0),
                Margin = new Padding(0, 0, 0, 6),
            });
            if (!string.IsNullOrWhiteSpace(update.Description))
            {
                details.Controls.Add(new Label
                {
                    Text = "What Microsoft says: " + update.Description.Trim(),
                    ForeColor = SystemColors.GrayText,
                    AutoSize = true,
                    MaximumSize = new Size(textWidth, 0),
                    Margin = new Padding(0, 0, 0, 6),
                });
            }
            if (Uri.TryCreate(update.Url, UriKind.Absolute, out Uri uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            {
                var link = new LinkLabel { Text = "Read Microsoft's page about this update", AutoSize = true, Margin = new Padding(0) };
                link.LinkClicked += (s, e) => OpenInBrowser(uri);
                details.Controls.Add(link);
            }

            Action refresh = () => header.Text = (details.Visible ? Expanded : Collapsed) + "   " + HeaderText(update);
            header.Click += (s, e) =>
            {
                details.Visible = !details.Visible;
                refresh();
                FitList();
            };
            refresh();

            rows.Controls.Add(header);
            rows.Controls.Add(details);
        }

        static string HeaderText(UpdateInfo update)
        {
            string size = update.SizeBytes >= 1024 * 1024
                ? ", " + (update.SizeBytes / (1024.0 * 1024.0)).ToString("0") + " MB"
                : "";
            return "[" + update.KindLabel + size + "]  " + update.Title;
        }

        /// <summary>Sizes the list to its contents, up to a limit, and keeps the window on screen.</summary>
        void FitList()
        {
            int limit = (int)(MaxListHeight * DeviceDpi / 96f);
            listPanel.Height = Math.Min(rows.PreferredSize.Height + 6, limit);

            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
        }

        /// <summary>
        /// Opens a web page through the desktop shell, so the browser doesn't inherit
        /// administrator rights when this prompt is running elevated.
        /// </summary>
        static void OpenInBrowser(Uri uri)
        {
            try
            {
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                Process.Start(new ProcessStartInfo(explorer, "\"" + uri.AbsoluteUri + "\"") { UseShellExecute = false });
            }
            catch (Exception ex)
            {
                App.Log("Could not open " + uri + ": " + ex.Message);
            }
        }

        void Decide(bool update)
        {
            UpdateChosen = update;
            decided = true;
            Close();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FitList();
            CenterToScreen();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (review) return;
            Native.KeepOnTop(Handle);
            keepOnTop.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 and "Close window" don't count as an answer. Let Windows itself shut down, though.
            if (!review && !decided && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            else keepOnTop.Stop();
            base.OnFormClosing(e);
        }
    }
}
