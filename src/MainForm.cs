using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace EverNupdate
{
    /// <summary>
    /// The settings window: status, the pause schedule, prompt settings, and install / uninstall.
    /// Opens from the notification-area icon, the Start menu, or by running the exe.
    /// </summary>
    sealed class MainForm : Form
    {
        readonly Label status = new Label { AutoSize = true, MinimumSize = new Size(500, 0), Margin = new Padding(0, 0, 0, 14) };

        // Pause schedule (machine-wide; applying it needs administrator approval)
        readonly NumericUpDown pauseDays = new NumericUpDown { Minimum = Pause.MinDays, Maximum = Pause.MaxDays, Width = 56, Margin = new Padding(6, 0, 6, 0) };
        readonly RadioButton everyDay = new RadioButton { Text = "Every day", AutoSize = true, Margin = new Padding(0, 0, 14, 0) };
        readonly RadioButton everyWeek = new RadioButton { Text = "Every week", AutoSize = true, Margin = new Padding(0, 0, 14, 0) };
        readonly RadioButton everyMonth = new RadioButton { Text = "Every month", AutoSize = true, Margin = new Padding(0, 0, 14, 0) };
        readonly RadioButton everyCustom = new RadioButton { Text = "Every", AutoSize = true, Margin = new Padding(0, 0, 0, 0) };
        readonly NumericUpDown customDays = new NumericUpDown { Minimum = 1, Maximum = Pause.MaxDays - 1, Width = 50, Margin = new Padding(4, 0, 4, 0) };
        readonly Button applySchedule = new Button { Text = "Apply schedule", AutoSize = true, MinimumSize = new Size(130, 30), Margin = new Padding(0, 0, 0, 0) };

        // Prompt settings (per user; saved as soon as they change)
        readonly NumericUpDown remindDays = new NumericUpDown { Minimum = 0, Maximum = 365, Width = 56, Margin = new Padding(6, 0, 6, 0) };
        readonly CheckBox includeOptional = new CheckBox { Text = "Also ask about optional updates (extra drivers and previews)", AutoSize = true, Margin = new Padding(0, 0, 0, 0) };

        readonly Button install = new Button { AutoSize = true, MinimumSize = new Size(110, 32), Margin = new Padding(0, 0, 8, 0) };
        readonly Button uninstall = new Button { Text = "Uninstall", AutoSize = true, MinimumSize = new Size(110, 32), Margin = new Padding(0, 0, 8, 0) };
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 400, ReshowDelay = 200 };
        readonly Label installHelp = new Label { ForeColor = SystemColors.GrayText, AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(0, 8, 0, 0) };
        bool loading = true;
        bool scheduleEdited;

        public MainForm()
        {
            Text = App.Name + " settings";
            Icon = AppIcon.Large;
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
            layout.Controls.Add(status);

            // --- Pause schedule ---
            var schedule = Section("Pause schedule");
            var howFar = Row();
            howFar.Controls.Add(Text_("Push the update date out by"));
            howFar.Controls.Add(pauseDays);
            howFar.Controls.Add(Text_("days (Windows allows up to " + Pause.MaxDays + ")"));
            var howOften = Row();
            howOften.Controls.Add(everyDay);
            howOften.Controls.Add(everyWeek);
            howOften.Controls.Add(everyMonth);
            howOften.Controls.Add(everyCustom);
            howOften.Controls.Add(customDays);
            howOften.Controls.Add(Text_("days"));
            schedule.Controls.Add(howFar);
            schedule.Controls.Add(new Label { Text = "Repeat schedule push automatically:", AutoSize = true, Margin = new Padding(0, 0, 0, 6) });
            schedule.Controls.Add(howOften);
            schedule.Controls.Add(new Label
            {
                Text = "Windows starts updating again when the date arrives, so it has to be pushed out again before then.",
                ForeColor = SystemColors.GrayText,
                AutoSize = true,
                MaximumSize = new Size(480, 0),
                Margin = new Padding(0, 0, 0, 8),
            });
            schedule.Controls.Add(applySchedule);
            schedule.Controls.Add(new Label
            {
                Text = "Saves the choices above and pushes the update date out right away. Asks for administrator approval.",
                ForeColor = SystemColors.GrayText,
                AutoSize = true,
                MaximumSize = new Size(480, 0),
                Margin = new Padding(0, 6, 0, 0),
            });
            tips.SetToolTip(applySchedule,
                "Saves how far out and how often the update date is pushed, for everyone on this PC,\n" +
                "and pushes the date out immediately using the new settings.\n" +
                "Nothing changes until you click this. Needs administrator approval.");
            layout.Controls.Add(Wrap("Pause schedule", schedule));

            // --- Prompt ---
            var prompt = Section("Update prompt");
            var remindRow = Row();
            remindRow.Controls.Add(Text_("Ask again about ignored updates after"));
            remindRow.Controls.Add(remindDays);
            remindRow.Controls.Add(Text_("days (0 = never ask again)"));
            prompt.Controls.Add(remindRow);
            prompt.Controls.Add(includeOptional);
            layout.Controls.Add(Wrap("Update prompt", prompt));

            var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 4, 0, 0) };
            buttons.Controls.Add(install);
            buttons.Controls.Add(uninstall);
            layout.Controls.Add(buttons);
            layout.Controls.Add(installHelp);
            Controls.Add(layout);
            tips.SetToolTip(uninstall,
                "Removes " + App.Name + " from this PC: its scheduled tasks, the notification-area icon,\n" +
                "the Start menu entry and its program files.\n" +
                "It also ends the pause, so Windows Update goes back to installing updates\n" +
                "and restarting on its own. Needs administrator approval.");

            EventHandler edited = (s, e) => { if (!loading) scheduleEdited = true; };
            pauseDays.ValueChanged += edited;
            customDays.ValueChanged += (s, e) => { if (!loading) { everyCustom.Checked = true; scheduleEdited = true; } };
            foreach (RadioButton option in new[] { everyDay, everyWeek, everyMonth, everyCustom }) option.CheckedChanged += edited;
            applySchedule.Click += (s, e) => ApplySchedule();

            remindDays.ValueChanged += (s, e) => { if (!loading) App.SetConfig("RemindAfterDays", (int)remindDays.Value); };
            includeOptional.CheckedChanged += (s, e) => { if (!loading) App.SetConfig("IncludeOptional", includeOptional.Checked ? 1 : 0); };

            install.Click += (s, e) => RunElevated("install --quiet");
            uninstall.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "Remove " + App.Name + " and let Windows Update run normally again?", App.Name,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    RunElevated("uninstall --quiet");
            };
            Activated += (s, e) => LoadState();
            LoadState();
        }

        static FlowLayoutPanel Section(string name) => new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 6, 8, 8),
        };

        static GroupBox Wrap(string title, Control content)
        {
            var box = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(520, 0), Margin = new Padding(0, 0, 0, 12) };
            box.Controls.Add(content);
            return box;
        }

        static FlowLayoutPanel Row() => new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 10),
        };

        static Label Text_(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(0, 4, 0, 0) };

        int ChosenInterval =>
            everyDay.Checked ? 1 : everyWeek.Checked ? 7 : everyMonth.Checked ? 30 : (int)customDays.Value;

        void ApplySchedule()
        {
            int days = (int)pauseDays.Value, interval = ChosenInterval;
            if (interval >= days)
            {
                MessageBox.Show(this,
                    "The date is pushed out by " + days + " days but only pushed again every " + interval + " days, " +
                    "so the pause would run out in between and Windows would start updating.\n\n" +
                    "Push it out by more days, or push it again more often.",
                    App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            scheduleEdited = false;
            RunElevated("set-schedule " + days + " " + interval + " --quiet");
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
                LoadState();
            }
        }

        void LoadState()
        {
            loading = true;
            bool installed = Installer.IsInstalled;
            bool paused = Pause.IsPaused(out DateTime expiry);
            status.Text =
                (paused
                    ? "Windows Update is paused until " + expiry.ToLocalTime().ToString("MMMM d, yyyy") + "."
                    : "Windows Update is not paused.") + "\n" +
                (installed
                    ? "The pause is kept going on the schedule below, and you are asked before anything is installed."
                    : "Not installed. Choose Install to pause updates and keep them paused.");

            // Don't overwrite schedule choices the user is in the middle of making.
            if (!scheduleEdited)
            {
                pauseDays.Value = Pause.Days;
                int interval = Pause.RenewEveryDays;
                everyDay.Checked = interval == 1;
                everyWeek.Checked = interval == 7;
                everyMonth.Checked = interval == 30;
                everyCustom.Checked = interval != 1 && interval != 7 && interval != 30;
                customDays.Value = Math.Max(customDays.Minimum, Math.Min(customDays.Maximum, interval));
            }
            applySchedule.Enabled = installed;

            remindDays.Value = Math.Max(remindDays.Minimum, Math.Min(remindDays.Maximum, App.ConfigInt("RemindAfterDays", 7)));
            includeOptional.Checked = App.ConfigInt("IncludeOptional", 0) != 0;
            install.Text = installed ? "Reinstall" : "Install";
            uninstall.Enabled = installed;
            tips.SetToolTip(install, installed
                ? "Sets " + App.Name + " up again from this copy of the program: replaces the installed files,\n" +
                  "re-creates the scheduled tasks, the Start menu entry and the notification-area icon,\n" +
                  "and pushes the update date out again. Your settings are kept.\n" +
                  "Use it to repair the app or after downloading a newer version. Needs administrator approval."
                : "Copies " + App.Name + " to Program Files, pauses Windows Update, and adds the scheduled tasks\n" +
                  "that keep it paused and check for updates, plus a notification-area icon and Start menu entry.\n" +
                  "Needs administrator approval.");
            installHelp.Text = installed
                ? "Reinstall repairs or upgrades the app and keeps your settings. " +
                  "Uninstall removes it and lets Windows Update install and restart on its own again."
                : "Install pauses Windows Update and keeps it paused on the schedule above.";
            loading = false;
        }
    }
}
