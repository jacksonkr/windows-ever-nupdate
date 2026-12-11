using System;
using System.Globalization;
using System.IO;

namespace EverNupdate
{
    /// <summary>
    /// Reads and writes the same registry values the Settings app writes when you pick
    /// "Pause updates". Windows allows a pause of at most 35 days from today, so the pause
    /// is re-written on a schedule (every day by default) to keep the end date rolling forward.
    /// </summary>
    static class Pause
    {
        const string UxSettings = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
        const string PolicySettings = @"SOFTWARE\Microsoft\WindowsUpdate\UpdatePolicy\Settings";
        const string TimeFormat = "yyyy-MM-ddTHH:mm:ssZ";
        public const int MaxDays = 35;   // Windows refuses a pause longer than this
        public const int MinDays = 2;

        /// <summary>How many days out the pause end date is pushed. Machine-wide setting.</summary>
        public static int Days => Math.Max(MinDays, Math.Min(MaxDays, App.MachineInt("PauseDays", MaxDays)));

        /// <summary>How many days pass between pushes. Always shorter than the pause itself.</summary>
        public static int RenewEveryDays => Math.Max(1, Math.Min(Days - 1, App.MachineInt("RenewEveryDays", 1)));

        /// <summary>Saves the schedule and applies it right away. Needs administrator rights.</summary>
        public static void SetSchedule(int days, int renewEveryDays)
        {
            days = Math.Max(MinDays, Math.Min(MaxDays, days));
            renewEveryDays = Math.Max(1, Math.Min(days - 1, renewEveryDays));
            using (var hklm = App.Hklm)
            using (var key = hklm.CreateSubKey(App.RegPath))
            {
                key.SetValue("PauseDays", days);
                key.SetValue("RenewEveryDays", renewEveryDays);
            }
            App.Log("Schedule set: push out " + days + " days, every " + renewEveryDays + " day(s)");
            Apply();
        }

        /// <summary>
        /// What the scheduled task runs. Pushes the date out if the chosen interval has passed since
        /// the last push, or if the pause is missing or about to run out.
        /// </summary>
        public static void RenewIfDue()
        {
            if (IsPaused(out DateTime expiry) && LastPush(out DateTime pushed))
            {
                TimeSpan sincePush = DateTime.UtcNow - pushed;
                TimeSpan left = expiry - DateTime.UtcNow;
                // One hour of slack so a task that fires a few seconds early still counts as a full day.
                bool due = sincePush >= TimeSpan.FromDays(RenewEveryDays) - TimeSpan.FromHours(1);
                if (!due && left > TimeSpan.FromDays(1)) return;
            }
            Apply();
        }

        static bool LastPush(out DateTime pushedUtc)
        {
            pushedUtc = DateTime.MinValue;
            try
            {
                using (var hklm = App.Hklm)
                using (var key = hklm.OpenSubKey(UxSettings))
                {
                    string text = key?.GetValue("PauseUpdatesStartTime") as string;
                    return text != null && DateTime.TryParse(text, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out pushedUtc);
                }
            }
            catch
            {
                return false;
            }
        }

        static readonly string[] StartValues =
            { "PauseUpdatesStartTime", "PauseFeatureUpdatesStartTime", "PauseQualityUpdatesStartTime" };
        static readonly string[] EndValues =
            { "PauseUpdatesExpiryTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesEndTime" };

        /// <summary>Pauses updates from now until Days from now. Needs administrator rights.</summary>
        public static DateTime Apply()
        {
            DateTime start = DateTime.UtcNow;
            DateTime end = start.AddDays(Days);
            string startText = start.ToString(TimeFormat, CultureInfo.InvariantCulture);
            string endText = end.ToString(TimeFormat, CultureInfo.InvariantCulture);

            using (var hklm = App.Hklm)
            using (var key = hklm.CreateSubKey(UxSettings))
            {
                foreach (string name in StartValues) key.SetValue(name, startText);
                foreach (string name in EndValues) key.SetValue(name, endText);
            }
            // Windows mirrors the pause here once it evaluates it; writing it up front means the
            // pause counts even before the next evaluation.
            string policyDate = start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            using (var hklm = App.Hklm)
            using (var key = hklm.CreateSubKey(PolicySettings))
            {
                key.SetValue("PausedFeatureStatus", 1);
                key.SetValue("PausedQualityStatus", 1);
                key.SetValue("PausedFeatureDate", policyDate);
                key.SetValue("PausedQualityDate", policyDate);
            }
            RefreshSettings();
            App.Log("Updates paused until " + end.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
            return end;
        }

        /// <summary>Removes the pause so Windows Update behaves normally again. Needs administrator rights.</summary>
        public static void Clear()
        {
            using (var hklm = App.Hklm)
            using (var key = hklm.OpenSubKey(UxSettings, writable: true))
            {
                if (key != null)
                {
                    foreach (string name in StartValues) key.DeleteValue(name, throwOnMissingValue: false);
                    foreach (string name in EndValues) key.DeleteValue(name, throwOnMissingValue: false);
                }
            }
            using (var hklm = App.Hklm)
            using (var key = hklm.OpenSubKey(PolicySettings, writable: true))
            {
                if (key != null)
                {
                    key.SetValue("PausedFeatureStatus", 0);
                    key.SetValue("PausedQualityStatus", 0);
                }
            }
            RefreshSettings();
            App.Log("Pause removed");
        }

        /// <summary>True when a pause is in effect; expiry is its end time in UTC.</summary>
        public static bool IsPaused(out DateTime expiryUtc)
        {
            expiryUtc = DateTime.MinValue;
            try
            {
                using (var hklm = App.Hklm)
                using (var key = hklm.OpenSubKey(UxSettings))
                {
                    string text = key?.GetValue("PauseUpdatesExpiryTime") as string;
                    if (text != null && DateTime.TryParse(text, CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out expiryUtc))
                        return expiryUtc > DateTime.UtcNow;
                }
            }
            catch { }
            return false;
        }

        /// <summary>Asks the update orchestrator to re-read its settings. Best effort.</summary>
        static void RefreshSettings()
        {
            try
            {
                string uso = Path.Combine(Environment.SystemDirectory, "UsoClient.exe");
                if (File.Exists(uso)) App.Run(uso, "RefreshSettings", out _);
            }
            catch (Exception ex)
            {
                App.Log("UsoClient RefreshSettings failed: " + ex.Message);
            }
        }
    }
}
