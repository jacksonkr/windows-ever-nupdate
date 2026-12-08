using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace EverNupdate
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string command = args.Length > 0 ? args[0].TrimStart('-', '/').ToLowerInvariant() : "";
            bool quiet = args.Any(a => a.TrimStart('-', '/').Equals("quiet", StringComparison.OrdinalIgnoreCase));

            try
            {
                switch (command)
                {
                    case "":
                        Application.Run(new MainForm());
                        return 0;

                    case "pause":       // scheduled task, runs as SYSTEM
                        Pause.Apply();
                        return 0;

                    case "resume":
                        if (!EnsureElevated(args)) return 1;
                        Pause.Clear();
                        return 0;

                    case "check":       // scheduled task, runs in the user's session
                        return Checker.Run(force: false);

                    case "check-now":
                        return Checker.Run(force: true);

                    case "update":      // install everything now, then offer the restart
                        if (!EnsureElevated(args)) return 1;
                        Application.Run(new ProgressForm());
                        return 0;

                    case "install":
                        if (!EnsureElevated(args)) return 1;
                        Installer.Install();
                        if (!quiet) Info("Installed. Windows Update is now paused, and the pause is renewed every day.");
                        return 0;

                    case "uninstall":
                        if (!EnsureElevated(args)) return 1;
                        Installer.Uninstall();
                        if (!quiet) Info("Uninstalled. Windows Update is no longer paused.");
                        return 0;

                    case "demo":        // show the prompt with made-up updates; changes nothing
                        using (var prompt = new PromptForm(new List<UpdateInfo>
                        {
                            new UpdateInfo
                            {
                                Title = "2026-12 Cumulative Update for Windows 11, version 26H2 (KB0000000)",
                                Kind = UpdateKind.Security, Severity = "Critical", SizeBytes = 812L * 1024 * 1024,
                                Description = "Install this update to resolve issues in Windows. For a complete listing of the issues that are included in this update, see the associated Microsoft Knowledge Base article for more information.",
                                Url = "https://support.microsoft.com/help/0000000",
                            },
                            new UpdateInfo
                            {
                                Title = "2026-12 .NET Framework 4.8.1 Update (KB0000001)",
                                Kind = UpdateKind.Other, SizeBytes = 71L * 1024 * 1024,
                                Description = "Install this update to resolve issues in the .NET Framework.",
                                Url = "https://support.microsoft.com/help/0000001",
                            },
                            new UpdateInfo
                            {
                                Title = "Example Corp. - Display - 32.0.1.1",
                                Kind = UpdateKind.Driver, SizeBytes = 640L * 1024 * 1024,
                                Description = "Example Corp. Display driver update released in November 2026.",
                            },
                        }))
                        {
                            Application.Run(prompt);
                            Info(prompt.UpdateChosen ? "You chose: Update and restart (demo, nothing was done)." : "You chose: Ignore.");
                        }
                        return 0;

                    default:
                        Info("Usage: EverNupdate.exe [install | uninstall | check-now | update | pause | resume | demo]");
                        return 2;
                }
            }
            catch (Exception ex)
            {
                App.Log(command + " failed: " + ex);
                if (!quiet && command != "pause" && command != "check")
                    MessageBox.Show(ex.Message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        /// <summary>If not elevated, re-runs the same command through UAC and returns false.</summary>
        static bool EnsureElevated(string[] args)
        {
            if (App.IsElevated) return true;
            App.RelaunchElevated(string.Join(" ", args), wait: false, out _);
            return false;
        }

        static void Info(string text)
        {
            MessageBox.Show(text, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
