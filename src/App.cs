using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace EverNupdate
{
    /// <summary>Shared constants and small helpers.</summary>
    static class App
    {
        public const string Name = "Windows Ever Nupdate";
        public const string ExeName = "EverNupdate.exe";
        public const string RegPath = @"SOFTWARE\WindowsEverNupdate";

        public static string ExePath => Assembly.GetExecutingAssembly().Location;

        public static string DataDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Name);

        public static bool IsElevated
        {
            get
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public static RegistryKey Hklm =>
            RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        /// <summary>
        /// A setting: the signed-in user's own value (HKCU) if there is one, otherwise the
        /// machine-wide value (HKLM), otherwise the default.
        /// </summary>
        public static int ConfigInt(string name, int fallback)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RegPath))
                {
                    if (key?.GetValue(name) is int own) return own;
                }
            }
            catch { }
            try
            {
                using (var hklm = Hklm)
                using (var key = hklm.OpenSubKey(RegPath))
                {
                    object value = key?.GetValue(name);
                    if (value is int i) return i;
                }
            }
            catch { }
            return fallback;
        }

        /// <summary>A machine-wide setting (HKLM only), or the default. Used by the SYSTEM task.</summary>
        public static int MachineInt(string name, int fallback)
        {
            try
            {
                using (var hklm = Hklm)
                using (var key = hklm.OpenSubKey(RegPath))
                {
                    if (key?.GetValue(name) is int value) return value;
                }
            }
            catch { }
            return fallback;
        }

        /// <summary>Saves a setting for the signed-in user. Needs no administrator rights.</summary>
        public static void SetConfig(string name, int value)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RegPath)) key.SetValue(name, value);
        }

        public static void Log(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine;
            foreach (string dir in new[] { DataDir, Path.GetTempPath() })
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "ever-nupdate.log"), line);
                    return;
                }
                catch { }
            }
        }

        /// <summary>Runs a console program hidden and returns its exit code and combined output.</summary>
        public static int Run(string file, string args, out string output)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                output = (stdout + stderr).Trim();
                return p.ExitCode;
            }
        }

        /// <summary>
        /// Starts this exe again with a UAC prompt. Returns false if the user declined the prompt.
        /// </summary>
        public static bool RelaunchElevated(string args, bool wait, out int exitCode)
        {
            exitCode = 0;
            try
            {
                var psi = new ProcessStartInfo(ExePath, args) { UseShellExecute = true, Verb = "runas" };
                using (var p = Process.Start(psi))
                {
                    if (wait && p != null)
                    {
                        p.WaitForExit();
                        exitCode = p.ExitCode;
                    }
                }
                return true;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED
            {
                return false;
            }
        }
    }

    static class Native
    {
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);

        /// <summary>Re-asserts the window above everything else without stealing keyboard focus.</summary>
        public static void KeepOnTop(IntPtr handle)
        {
            SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }
}
