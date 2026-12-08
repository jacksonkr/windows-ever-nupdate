using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EverNupdate
{
    /// <summary>Looks for updates and, when there are some, shows the prompt and acts on the answer.</summary>
    static class Checker
    {
        /// <param name="force">Ask even about updates already ignored, and say so when there are none.</param>
        public static int Run(bool force)
        {
            // One prompt per desktop session at a time.
            using (var mutex = new Mutex(true, @"Local\WindowsEverNupdate.Check", out bool isFirst))
            {
                if (!isFirst) return 0;

                List<UpdateInfo> updates;
                try
                {
                    updates = Updates.Search();
                }
                catch (Exception ex)
                {
                    App.Log("Update search failed: " + ex.Message.Trim());
                    if (force) MessageBox.Show("Could not check for updates:\n\n" + ex.Message.Trim(), App.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }

                if (updates.Count == 0)
                {
                    if (force) MessageBox.Show("No updates are waiting.", App.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                if (!force && AlreadyIgnored(updates)) return 0;

                while (true)
                {
                    bool update;
                    using (var prompt = new PromptForm(updates))
                    {
                        Application.Run(prompt);
                        update = prompt.UpdateChosen;
                    }

                    if (!update)
                    {
                        RememberIgnored(updates);
                        App.Log("User ignored " + updates.Count + " update(s)");
                        return 0;
                    }

                    App.Log("User chose update and restart");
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

        /// <summary>
        /// True when every available update was already ignored and the reminder period hasn't passed.
        /// RemindAfterDays = 0 means ignored updates are never brought up again.
        /// </summary>
        static bool AlreadyIgnored(List<UpdateInfo> updates)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(App.RegPath))
                {
                    if (key == null) return false;
                    var ignored = new HashSet<string>(key.GetValue("Ignored") as string[] ?? new string[0]);
                    if (!updates.All(u => ignored.Contains(u.Key))) return false;

                    int remindDays = App.ConfigInt("RemindAfterDays", 7);
                    if (remindDays <= 0) return true;
                    string when = key.GetValue("IgnoredAt") as string;
                    return DateTime.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime at)
                        && DateTime.UtcNow - at.ToUniversalTime() < TimeSpan.FromDays(remindDays);
                }
            }
            catch
            {
                return false;
            }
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
