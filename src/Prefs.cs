namespace PolicyVice
{
    using System;
    using Microsoft.Win32;

    // PolicyVice's own settings for the signed-in Windows user, under HKCU\Software\PolicyVice.
    public static class Prefs
    {
        const string Key = @"Software\PolicyVice";

        // Set for a screenshot run, so nothing is written to the registry.
        public static bool ReadOnly;

        public static string Location
        {
            get { return @"HKEY_CURRENT_USER\" + Key; }
        }

        public static bool GetBool(string name, bool fallback)
        {
            string v = Get(name, null);
            if (v == null) return fallback;
            return v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
        }

        public static void SetBool(string name, bool value)
        {
            Set(name, value ? "1" : "0");
        }

        public static int GetInt(string name, int fallback, int min, int max)
        {
            int n = GetInt(name, fallback);
            return n < min ? min : n > max ? max : n;
        }

        // Removes every PolicyVice setting of this user.
        public static void Reset()
        {
            if (ReadOnly) return;
            try { Registry.CurrentUser.DeleteSubKeyTree(Key, false); } catch (Exception) { }
        }

        public static string Get(string name, string fallback)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    object v = k == null ? null : k.GetValue(name);
                    return v == null ? fallback : Convert.ToString(v);
                }
            }
            catch (Exception) { return fallback; }
        }

        public static int GetInt(string name, int fallback)
        {
            int n;
            return int.TryParse(Get(name, null), out n) ? n : fallback;
        }

        public static void Set(string name, string value)
        {
            if (ReadOnly) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    if (value == null) k.DeleteValue(name, false);
                    else k.SetValue(name, value);
                }
            }
            catch (Exception) { }
        }
    }

    public sealed class PrefsSettingStore : ISettingStore
    {
        public string Get(string name) { return Prefs.Get(name, null); }
        public void Set(string name, string value) { Prefs.Set(name, value); }
    }
}
