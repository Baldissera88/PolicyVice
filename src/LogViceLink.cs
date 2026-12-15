namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text;
    using Microsoft.Win32;

    // Opens logs in LogVice. LogVice takes file paths and event channels ("evt:<channel>") on its command line.
    public static class LogViceLink
    {
        public const string MdmAdmin = ToolLink.MdmAdmin;
        public const string MdmOperational = ToolLink.MdmOperational;
        public const string GroupPolicy = ToolLink.GroupPolicy;
        public const string Aad = ToolLink.Aad;

        public static string ImeFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\IntuneManagementExtension\Logs"); }
        }

        public static string ImeLog
        {
            get { return Path.Combine(ImeFolder, "IntuneManagementExtension.log"); }
        }

        // IntuneManagementExtension.log, and AppWorkload.log when it exists (Win32 app installs on newer IME versions).
        public static string[] ImeLogs()
        {
            List<string> list = new List<string>();
            list.Add(ImeLog);
            try
            {
                string work = Path.Combine(ImeFolder, "AppWorkload.log");
                if (File.Exists(work)) list.Add(work);
            }
            catch (Exception) { }
            return list.ToArray();
        }

        public static string Find()
        {
            return Find(ToolGet.LogVice);
        }

        // Where one of the Vice tools is on this PC, or null: the path the user chose, where its MSI registered it, beside PolicyVice,
        // Program Files, and the copies Download keeps.
        public static string Find(ToolGet tool)
        {
            string beside = null;
            try { beside = Path.GetDirectoryName(Program.Location); } catch (Exception) { }
            return tool.Find(Prefs.Get(tool.PrefName, null), Program.IsAdmin, InstallDir, AppPath, beside, File.Exists);
        }

        // InstallDir under HKLM\Software\<name>, which the tool's MSI writes.
        static string InstallDir(string name)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(@"Software\" + name))
                {
                    object dir = k == null ? null : k.GetValue("InstallDir");
                    return dir == null ? null : Convert.ToString(dir);
                }
            }
            catch (Exception) { return null; }
        }

        static string AppPath(string exeName)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = hklm.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + exeName))
                {
                    object exe = k == null ? null : k.GetValue(null);
                    return exe == null ? null : Convert.ToString(exe);
                }
            }
            catch (Exception) { return null; }
        }

        // The theme PolicyVice runs in: the one given with --theme for this run, else the saved one.
        static string ThemeName
        {
            get { return Program.ThemeOverride ?? Theme.SavedName(); }
        }

        // The version of a tool's exe, or null when it cannot be read.
        public static string VersionOf(string exe)
        {
            return ToolGet.VersionOf(exe);
        }

        // True when this LogVice.exe knows the line, time, find and theme options (LogVice 2 and later).
        public static bool CanJump(string exe)
        {
            return ToolLink.SupportsJump(VersionOf(exe));
        }

        // Opens LogVice on the targets, with the jump options when this LogVice knows them. The theme is PolicyVice's own.
        public static bool Open(string exe, LogViceJump jump, string[] targets)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            LogViceJump use = new LogViceJump();
            if (jump != null) { use.Line = jump.Line; use.Time = jump.Time; use.Find = jump.Find; use.Theme = jump.Theme; }
            if (use.Theme == null) use.Theme = ThemeName;
            ProcessStartInfo psi = new ProcessStartInfo(exe, ToolLink.BuildArguments(targets, use, VersionOf(exe)));
            psi.UseShellExecute = false;
            Process.Start(psi);
            return true;
        }

        // Opens TrackVice with the theme of PolicyVice. TrackVice shows the devices of its own storage, so no file is passed.
        public static bool OpenTrackVice(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            ProcessStartInfo psi = new ProcessStartInfo(exe, ToolLink.TrackViceArguments(ThemeName));
            psi.UseShellExecute = false;
            Process.Start(psi);
            return true;
        }
    }
}
