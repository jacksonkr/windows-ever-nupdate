using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;

namespace EverNupdate
{
    /// <summary>
    /// Copies the app to Program Files and registers its two scheduled tasks:
    ///   Pause — runs as SYSTEM at boot and once a day, pushing the pause end date forward.
    ///   Check — runs in the signed-in user's session, looks for updates and shows the prompt.
    /// </summary>
    static class Installer
    {
        const string TaskFolder = App.Name;
        const string PauseTask = TaskFolder + @"\Pause";
        const string CheckTask = TaskFolder + @"\Check";
        const string TrayTask = TaskFolder + @"\Tray";

        static string Shortcut => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), App.Name + ".lnk");

        public static string InstallDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), App.Name);
        public static string InstalledExe => Path.Combine(InstallDir, App.ExeName);

        static string SchTasks => Path.Combine(Environment.SystemDirectory, "schtasks.exe");

        public static bool IsInstalled =>
            File.Exists(InstalledExe) && App.Run(SchTasks, "/Query /TN \"" + CheckTask + "\"", out _) == 0;   // the Pause task is hidden from non-administrators

        public static void Install()
        {
            Directory.CreateDirectory(InstallDir);
            if (!string.Equals(Path.GetFullPath(App.ExePath), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase))
            {
                StopInstalledCopies();   // a running copy (the tray icon) would lock the file
                File.Copy(App.ExePath, InstalledExe, overwrite: true);
            }

            // Log folder that both the SYSTEM task and the signed-in user can write to.
            Directory.CreateDirectory(App.DataDir);
            App.Run(Path.Combine(Environment.SystemDirectory, "icacls.exe"),
                "\"" + App.DataDir + "\" /grant *S-1-5-32-545:(OI)(CI)M", out _);

            using (var hklm = App.Hklm)
            using (var key = hklm.CreateSubKey(App.RegPath))
            {
                if (key.GetValue("RemindAfterDays") == null) key.SetValue("RemindAfterDays", 7);
                if (key.GetValue("IncludeOptional") == null) key.SetValue("IncludeOptional", 0);
            }

            RegisterTask(PauseTask, PauseTaskXml());
            RegisterTask(CheckTask, CheckTaskXml());
            RegisterTask(TrayTask, TrayTaskXml());
            CreateShortcut();
            Pause.Apply();
            // Starting the tray icon through its task runs it as the signed-in user, not elevated.
            App.Run(SchTasks, "/Run /TN \"" + TrayTask + "\"", out _);
            App.Log("Installed to " + InstallDir);
        }

        public static void Uninstall()
        {
            App.Run(SchTasks, "/Delete /TN \"" + PauseTask + "\" /F", out _);
            App.Run(SchTasks, "/Delete /TN \"" + CheckTask + "\" /F", out _);
            App.Run(SchTasks, "/Delete /TN \"" + TrayTask + "\" /F", out _);
            StopInstalledCopies();
            try { File.Delete(Shortcut); } catch { }
            try
            {
                dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                scheduler.Connect();
                scheduler.GetFolder("\\").DeleteFolder(TaskFolder, 0);
            }
            catch { }

            Pause.Clear();
            using (var hklm = App.Hklm) hklm.DeleteSubKeyTree(App.RegPath, throwOnMissingSubKey: false);
            App.Log("Uninstalled");

            // A running exe can't delete itself, so hand the folder removal to cmd after we exit.
            if (Directory.Exists(InstallDir))
            {
                Process.Start(new ProcessStartInfo("cmd.exe",
                    "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + InstallDir + "\"")
                { UseShellExecute = false, CreateNoWindow = true });
            }
        }

        /// <summary>Ends other running copies of the installed exe, such as the tray icon.</summary>
        static void StopInstalledCopies()
        {
            int self = Process.GetCurrentProcess().Id;
            foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(App.ExeName)))
            {
                try
                {
                    if (process.Id == self) continue;
                    if (!string.Equals(process.MainModule.FileName, InstalledExe, StringComparison.OrdinalIgnoreCase)) continue;
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch { }
                finally
                {
                    process.Dispose();
                }
            }
        }

        /// <summary>Start menu entry, which can also be pinned to the taskbar.</summary>
        static void CreateShortcut()
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic link = shell.CreateShortcut(Shortcut);
                link.TargetPath = InstalledExe;
                link.WorkingDirectory = InstallDir;
                link.Description = "Settings for " + App.Name;
                link.Save();
            }
            catch (Exception ex)
            {
                App.Log("Could not create the Start menu shortcut: " + ex.Message);
            }
        }

        static void RegisterTask(string name, string xml)
        {
            string file = Path.Combine(Path.GetTempPath(), "ever-nupdate-" + Guid.NewGuid().ToString("N") + ".xml");
            File.WriteAllText(file, xml, Encoding.Unicode);
            try
            {
                int code = App.Run(SchTasks, "/Create /TN \"" + name + "\" /XML \"" + file + "\" /F", out string output);
                if (code != 0) throw new InvalidOperationException("Could not create scheduled task '" + name + "': " + output);
            }
            finally
            {
                try { File.Delete(file); } catch { }
            }
        }

        const string TaskHeader =
            "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
            "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n";

        static string Settings(string executionTimeLimit) =>
            "  <Settings>\r\n" +
            "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
            "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
            "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
            "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
            "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
            "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
            "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
            "    <Enabled>true</Enabled>\r\n" +
            "    <Hidden>false</Hidden>\r\n" +
            "    <ExecutionTimeLimit>" + executionTimeLimit + "</ExecutionTimeLimit>\r\n" +
            "    <Priority>7</Priority>\r\n" +
            "  </Settings>\r\n";

        static string Action(string arguments) =>
            "  <Actions Context=\"Author\">\r\n" +
            "    <Exec>\r\n" +
            "      <Command>" + SecurityElement.Escape("\"" + InstalledExe + "\"") + "</Command>\r\n" +
            "      <Arguments>" + arguments + "</Arguments>\r\n" +
            "    </Exec>\r\n" +
            "  </Actions>\r\n" +
            "</Task>\r\n";

        static string PauseTaskXml() =>
            TaskHeader +
            "  <RegistrationInfo>\r\n" +
            "    <Description>Keeps Windows Update paused by moving the pause end date forward every day.</Description>\r\n" +
            "  </RegistrationInfo>\r\n" +
            "  <Triggers>\r\n" +
            "    <BootTrigger><Enabled>true</Enabled></BootTrigger>\r\n" +
            "    <CalendarTrigger>\r\n" +
            "      <StartBoundary>2026-01-01T09:00:00</StartBoundary>\r\n" +
            "      <Enabled>true</Enabled>\r\n" +
            "      <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>\r\n" +
            "    </CalendarTrigger>\r\n" +
            "  </Triggers>\r\n" +
            "  <Principals>\r\n" +
            "    <Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal>\r\n" +
            "  </Principals>\r\n" +
            Settings("PT10M") +
            Action("pause");

        // Runs as whoever is signed in. For an administrator account "HighestAvailable" gives the task
        // an elevated token, so "Update and restart" needs no UAC prompt.
        static string CheckTaskXml() =>
            TaskHeader +
            "  <RegistrationInfo>\r\n" +
            "    <Description>Checks for Windows updates and asks whether to install them and restart.</Description>\r\n" +
            "  </RegistrationInfo>\r\n" +
            "  <Triggers>\r\n" +
            "    <LogonTrigger><Enabled>true</Enabled><Delay>PT2M</Delay></LogonTrigger>\r\n" +
            "    <CalendarTrigger>\r\n" +
            "      <Repetition><Interval>PT6H</Interval><Duration>P1D</Duration><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>\r\n" +
            "      <StartBoundary>2026-01-01T10:00:00</StartBoundary>\r\n" +
            "      <Enabled>true</Enabled>\r\n" +
            "      <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>\r\n" +
            "    </CalendarTrigger>\r\n" +
            "  </Triggers>\r\n" +
            "  <Principals>\r\n" +
            "    <Principal id=\"Author\"><GroupId>S-1-5-32-545</GroupId><RunLevel>HighestAvailable</RunLevel></Principal>\r\n" +
            "  </Principals>\r\n" +
            Settings("PT0S") +
            Action("check");

        // The notification-area icon. Runs as whoever signs in, without administrator rights.
        static string TrayTaskXml() =>
            TaskHeader +
            "  <RegistrationInfo>\r\n" +
            "    <Description>Shows the Windows Ever Nupdate icon in the notification area.</Description>\r\n" +
            "  </RegistrationInfo>\r\n" +
            "  <Triggers>\r\n" +
            "    <LogonTrigger><Enabled>true</Enabled></LogonTrigger>\r\n" +
            "  </Triggers>\r\n" +
            "  <Principals>\r\n" +
            "    <Principal id=\"Author\"><GroupId>S-1-5-32-545</GroupId><RunLevel>LeastPrivilege</RunLevel></Principal>\r\n" +
            "  </Principals>\r\n" +
            Settings("PT0S") +
            Action("tray");
    }
}
