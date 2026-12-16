using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace EverNupdate
{
    enum UpdateKind { Security, Critical, Driver, Other }

    sealed class UpdateInfo
    {
        public string Key;          // update id + revision; identifies this exact update
        public string Title;
        public UpdateKind Kind = UpdateKind.Other;
        public long SizeBytes;
        public string Severity;     // Microsoft's rating for security updates, e.g. "Critical"; may be empty
        public string Description;  // Microsoft's own description of the update
        public string Url;          // Microsoft's page about the update; may be empty
        public bool MayNeedRestart = true;

        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case UpdateKind.Security: return "Security";
                    case UpdateKind.Critical: return "Critical fix";
                    case UpdateKind.Driver: return "Driver";
                    default: return "Update";
                }
            }
        }

        /// <summary>Plain-language reason to install this update.</summary>
        public string Why
        {
            get
            {
                string why;
                switch (Kind)
                {
                    case UpdateKind.Security:
                        why = "Fixes security weaknesses that attackers can use to get into this PC or its data. " +
                              "Security updates are the most important ones to install.";
                        if (!string.IsNullOrEmpty(Severity)) why += " Microsoft rates this one " + Severity + ".";
                        break;
                    case UpdateKind.Critical:
                        why = "Fixes a serious problem that affects many PCs, such as crashes or lost data.";
                        break;
                    case UpdateKind.Driver:
                        why = "Newer software for a piece of hardware in this PC. It can fix glitches or improve how that " +
                              "device works. If the device is working fine, this one is less urgent.";
                        break;
                    default:
                        why = "Bug fixes and reliability improvements for Windows or one of its components.";
                        break;
                }
                return why + (MayNeedRestart ? " It may need a restart to finish." : " It installs without a restart.");
            }
        }
    }

    sealed class InstallOutcome
    {
        public int Total, Succeeded, Failed;
        public bool RebootRequired;
        public readonly List<string> Errors = new List<string>();
    }

    /// <summary>
    /// Talks to the Windows Update Agent COM API (the same one Windows itself uses) to list,
    /// download and install updates. COM objects are used on the thread that created them.
    /// </summary>
    static class Updates
    {
        // Microsoft Defender definition updates: frequent, never need a restart, and not worth a prompt.
        const string DefinitionUpdatesCategory = "e0789628-ce08-4437-be74-2495b842f43b";
        const string SecurityUpdatesCategory = "0fa1201d-4330-4fa8-8ae9-b877473b6441";
        const string CriticalUpdatesCategory = "e6cf1350-c01b-414d-a61f-263d14d133b4";
        const int DriverType = 2;

        static UpdateKind KindOf(dynamic update)
        {
            if ((int)update.Type == DriverType) return UpdateKind.Driver;
            var kind = UpdateKind.Other;
            dynamic categories = update.Categories;
            for (int i = 0; i < (int)categories.Count; i++)
            {
                string id = ((string)categories.Item(i).CategoryID).ToLowerInvariant();
                if (id == SecurityUpdatesCategory) return UpdateKind.Security;
                if (id == CriticalUpdatesCategory) kind = UpdateKind.Critical;
            }
            return kind;
        }

        static dynamic Create(string progId)
        {
            return Activator.CreateInstance(Type.GetTypeFromProgID(progId, throwOnError: true));
        }

        static dynamic NewSession()
        {
            dynamic session = Create("Microsoft.Update.Session");
            session.ClientApplicationID = App.Name;
            return session;
        }

        /// <summary>Updates this app should tell the user about.</summary>
        static bool Wanted(dynamic update)
        {
            dynamic categories = update.Categories;
            for (int i = 0; i < (int)categories.Count; i++)
            {
                string id = (string)categories.Item(i).CategoryID;
                if (string.Equals(id, DefinitionUpdatesCategory, StringComparison.OrdinalIgnoreCase)) return false;
            }
            // Optional updates (the ones under "Optional updates" in Settings, which Windows never
            // installs on its own) are skipped unless enabled.
            bool optional = (bool)update.BrowseOnly || !(bool)update.AutoSelectOnWebSites;
            if (optional && App.ConfigInt("IncludeOptional", 0) == 0) return false;
            // Software updates that stop to ask questions can't be installed unattended.
            // Drivers report this flag routinely and install silently anyway.
            if ((int)update.Type != DriverType && (bool)update.InstallationBehavior.CanRequestUserInput) return false;
            return true;
        }

        static List<dynamic> SearchWanted(dynamic session)
        {
            dynamic result = session.CreateUpdateSearcher().Search("IsInstalled=0 and IsHidden=0");
            var wanted = new List<dynamic>();
            dynamic updates = result.Updates;
            for (int i = 0; i < (int)updates.Count; i++)
            {
                dynamic update = updates.Item(i);
                if (Wanted(update)) wanted.Add(update);
            }
            return wanted;
        }

        /// <summary>Lists available updates. Works without administrator rights.</summary>
        public static List<UpdateInfo> Search()
        {
            var list = new List<UpdateInfo>();
            foreach (dynamic update in SearchWanted(NewSession()))
            {
                string url = update.SupportUrl as string;
                if (string.IsNullOrEmpty(url) && (int)update.MoreInfoUrls.Count > 0) url = (string)update.MoreInfoUrls.Item(0);
                list.Add(new UpdateInfo
                {
                    Key = (string)update.Identity.UpdateID + "/" + (int)update.Identity.RevisionNumber,
                    Title = (string)update.Title,
                    Kind = KindOf(update),
                    SizeBytes = Convert.ToInt64(update.MaxDownloadSize),
                    Severity = update.MsrcSeverity as string,
                    Description = update.Description as string,
                    Url = url,
                    MayNeedRestart = (int)update.InstallationBehavior.RebootBehavior != 0,
                });
            }
            SaveCount(list.Count);
            return list;
        }

        /// <summary>
        /// Downloads and installs every available update. Needs administrator rights.
        /// If nothing installs while updates are paused, lifts the pause and tries once more.
        /// The pause is put back before returning.
        /// </summary>
        public static InstallOutcome InstallAll(Action<string, int, int> report)
        {
            bool wasPaused = Pause.IsPaused(out _);
            InstallOutcome outcome = Attempt(report);

            if (wasPaused && outcome.Total > 0 && outcome.Succeeded == 0)
            {
                App.Log("Nothing installed while paused; retrying with the pause lifted");
                Pause.Clear();
                outcome = Attempt(report);
            }
            if (wasPaused || Installer.IsInstalled) Pause.Apply();
            SaveCount(outcome.Total - outcome.Succeeded);
            return outcome;
        }

        /// <summary>
        /// Remembers how many updates the last search found, for the notification-area icon's tooltip.
        /// Saved for the signed-in user; the icon reads it back with <see cref="LastCount"/>.
        /// </summary>
        static void SaveCount(int count)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(App.RegPath)) key.SetValue("UpdateCount", count, RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                App.Log("Could not save the update count: " + ex.Message);
            }
        }

        /// <summary>How many updates the last search found, or -1 if no search has finished yet.</summary>
        public static int LastCount()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(App.RegPath))
                    return key?.GetValue("UpdateCount") is int count ? count : -1;
            }
            catch
            {
                return -1;
            }
        }

        static InstallOutcome Attempt(Action<string, int, int> report)
        {
            var outcome = new InstallOutcome();
            report("Checking for updates…", 0, 0);
            dynamic session = NewSession();
            List<dynamic> updates = SearchWanted(session);
            outcome.Total = updates.Count;

            for (int i = 0; i < updates.Count; i++)
            {
                dynamic update = updates[i];
                string title = (string)update.Title;
                try
                {
                    if (!(bool)update.EulaAccepted) update.AcceptEula();
                    dynamic batch = Create("Microsoft.Update.UpdateColl");
                    batch.Add(update);

                    if (!(bool)update.IsDownloaded)
                    {
                        report("Downloading: " + title, i, updates.Count);
                        dynamic downloader = session.CreateUpdateDownloader();
                        downloader.Updates = batch;
                        downloader.Download();
                    }

                    report("Installing: " + title, i, updates.Count);
                    dynamic installer = session.CreateUpdateInstaller();
                    installer.Updates = batch;
                    dynamic result = installer.Install();

                    int code = (int)result.ResultCode; // 2 = succeeded, 3 = succeeded with errors
                    if ((bool)result.RebootRequired) outcome.RebootRequired = true;
                    if (code == 2 || code == 3)
                    {
                        outcome.Succeeded++;
                        App.Log("Installed: " + title);
                    }
                    else
                    {
                        outcome.Failed++;
                        string error = title + " (result " + code + ", 0x" + ((int)result.HResult).ToString("X8") + ")";
                        outcome.Errors.Add(error);
                        App.Log("Failed: " + error);
                    }
                }
                catch (Exception ex)
                {
                    outcome.Failed++;
                    outcome.Errors.Add(title + " (" + ex.Message.Trim() + ")");
                    App.Log("Failed: " + title + ": " + ex.Message.Trim());
                }
            }

            try
            {
                if ((bool)Create("Microsoft.Update.SystemInfo").RebootRequired) outcome.RebootRequired = true;
            }
            catch { }
            report("Finished", updates.Count, updates.Count);
            return outcome;
        }
    }
}
