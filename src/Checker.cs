using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EverNupdate
{
    enum CheckMode
    {
        /// <summary>The scheduled check: silent unless there is something new, then the must-answer prompt.</summary>
        Background,
        /// <summary>"Check for Windows updates" from the menu: always reports what it found.</summary>
        Manual,
        /// <summary>"See bypassed updates" from the menu: a normal window listing what is waiting.</summary>
        Bypassed,
    }

    /// <summary>Looks for updates and shows the right window for how the check was started.</summary>
    static class Checker
    {
        public static int Run(CheckMode mode)
        {
            // One of these windows per desktop session at a time.
            using (var mutex = new Mutex(true, @"Local\WindowsEverNupdate.Check", out bool isFirst))
            {
                if (!isFirst) return 0;

                List<UpdateInfo> updates;
                Exception error = null;
                if (mode == CheckMode.Background)
                {
                    updates = null;
                    try { updates = Updates.Search(); }
                    catch (Exception ex) { error = ex; }
                }
                else
                {
                    using (var busy = new BusyForm())
                    {
                        Application.Run(busy);
                        updates = busy.Result;
                        error = busy.Error;
                    }
                }

                if (error != null || updates == null)
                {
                    string message = error?.Message.Trim() ?? "The search did not finish.";
                    App.Log("Update search failed: " + message);
                    if (mode != CheckMode.Background)
                        MessageBox.Show("Could not check for updates:\n\n" + message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }

                if (updates.Count == 0)
                {
                    if (mode == CheckMode.Manual)
                        MessageBox.Show("No updates are waiting.", App.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    if (mode == CheckMode.Bypassed)
                        MessageBox.Show("Nothing has been bypassed. This PC has every update Windows is offering.", App.Name,
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                if (mode == CheckMode.Background && AlreadyIgnored(updates)) return 0;

                bool review = mode == CheckMode.Bypassed;
                while (true)
                {
                    bool update;
                    using (var prompt = new PromptForm(updates, review, review ? IgnoredNote(updates) : null))
                    {
                        Application.Run(prompt);
                        update = prompt.UpdateChosen;
                    }

                    if (!update)
                    {
                        if (!review)
                        {
                            RememberIgnored(updates);
                            App.Log("User ignored " + updates.Count + " update(s)");
                        }
                        return 0;
                    }

                    App.Log("User chose to install " + updates.Count + " update(s) and restart");
                    if (App.IsElevated)
                    {
                        Application.Run(new ProgressForm());
                        return 0;
                    }
                    // Installing needs administrator rights. If the UAC prompt is declined, ask again.
                    if (App.RelaunchElevated("update", wait: true, out _)) return 0;
                }
            }
        }

        static HashSet<string> ReadIgnored(out DateTime ignoredAtUtc)
        {
            ignoredAtUtc = DateTime.MinValue;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(App.RegPath))
                {
                    if (key == null) return new HashSet<string>();
                    string when = key.GetValue("IgnoredAt") as string;
                    if (DateTime.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime at))
                        ignoredAtUtc = at.ToUniversalTime();
                    return new HashSet<string>(key.GetValue("Ignored") as string[] ?? new string[0]);
                }
            }
            catch
            {
                return new HashSet<string>();
            }
        }

        /// <summary>
        /// True when every available update was already ignored and the reminder period hasn't passed.
        /// RemindAfterDays = 0 means ignored updates are never brought up again.
        /// </summary>
        static bool AlreadyIgnored(List<UpdateInfo> updates)
        {
            HashSet<string> ignored = ReadIgnored(out DateTime ignoredAt);
            if (!updates.All(u => ignored.Contains(u.Key))) return false;

            int remindDays = App.ConfigInt("RemindAfterDays", 7);
            if (remindDays <= 0) return true;
            return ignoredAt != DateTime.MinValue && DateTime.UtcNow - ignoredAt < TimeSpan.FromDays(remindDays);
        }

        /// <summary>For the bypassed-updates window: says when the user chose Ignore, if they did.</summary>
        static string IgnoredNote(List<UpdateInfo> updates)
        {
            HashSet<string> ignored = ReadIgnored(out DateTime ignoredAt);
            if (ignoredAt == DateTime.MinValue || !updates.Any(u => ignored.Contains(u.Key))) return null;
            string when = ignoredAt.ToLocalTime().ToString("MMMM d");
            return updates.All(u => ignored.Contains(u.Key))
                ? "You chose Ignore for these on " + when + "."
                : "You chose Ignore for some of these on " + when + ". The rest are newer.";
        }

        static void RememberIgnored(List<UpdateInfo> updates)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(App.RegPath))
            {
                key.SetValue("Ignored", updates.Select(u => u.Key).ToArray(), RegistryValueKind.MultiString);
                key.SetValue("IgnoredAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            }
        }
    }
}
