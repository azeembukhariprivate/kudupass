// KUDUPASS's settings, kept in the registry for the current user. No password, key or part of the list is ever kept here.
// lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace Kudupass.Core
{
    /// <summary>How the app looks: like Windows, always light, or always dark.</summary>
    public enum ThemeMode { System, Light, Dark }

    public static class Settings
    {
        /// <summary>Where the settings are (the self-test uses a key of its own).</summary>
        public static string KeyPath = @"Software\KUDUPASS";

        private static string Get(string name, string fallback)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
                    return key?.GetValue(name) as string ?? fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private static void Set(string name, string value)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
                    key?.SetValue(name, value ?? string.Empty);
            }
            catch
            {
                // Settings are best-effort.
            }
        }

        private static bool GetBool(string name, bool fallback) => Get(name, fallback ? "1" : "0") == "1";
        private static void SetBool(string name, bool value) => Set(name, value ? "1" : "0");
        private static int GetInt(string name, int fallback) => int.TryParse(Get(name, fallback.ToString()), out var v) ? v : fallback;
        private static void SetInt(string name, int value) => Set(name, value.ToString());
        private static T GetEnum<T>(string name, T fallback) where T : struct => Enum.TryParse(Get(name, fallback.ToString()), out T v) ? v : fallback;

        public static ThemeMode Theme
        {
            get => GetEnum("Theme", ThemeMode.System);
            set => Set("Theme", value.ToString());
        }

        public static bool CheckForUpdates
        {
            get => GetBool("CheckForUpdates", true);
            set => SetBool("CheckForUpdates", value);
        }

        public static string SkippedVersion
        {
            get => Get("SkippedVersion", string.Empty);
            set => Set("SkippedVersion", value);
        }

        /// <summary>The password files opened, newest first (where they are, never what's in them).</summary>
        public static List<string> Recent
        {
            get => Get("Recent", string.Empty).Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            set => Set("Recent", string.Join("\n", (value ?? new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase).Take(8)));
        }

        /// <summary>Puts a file first in the list of files opened.</summary>
        public static void Opened(string path)
        {
            var list = Recent;
            list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, path);
            Recent = list;
        }

        /// <summary>Lock after this many minutes unused (0: only when Windows locks or sleeps, or by hand).</summary>
        public static int LockMinutes
        {
            get => GetInt("LockMinutes", 5);
            set => SetInt("LockMinutes", value);
        }

        /// <summary>A copied password is taken off the clipboard after this many seconds.</summary>
        public static int ClipboardSeconds
        {
            get => GetInt("ClipboardSeconds", 30);
            set => SetInt("ClipboardSeconds", value);
        }

        /// <summary>The password maker's last choices.</summary>
        public static GeneratorOptions Generator
        {
            get
            {
                var o = new GeneratorOptions();
                var parts = Get("Generator", string.Empty).Split(';');
                if (parts.Length != 10) return o;
                o.Words = parts[0] == "1";
                if (int.TryParse(parts[1], out var l)) o.Length = l;
                o.Lower = parts[2] == "1";
                o.Upper = parts[3] == "1";
                o.Digits = parts[4] == "1";
                o.Symbols = parts[5] == "1";
                o.NoLookAlikes = parts[6] == "1";
                if (int.TryParse(parts[7], out var w)) o.WordCount = w;
                o.CapitalWords = parts[8] == "1";
                o.AddNumber = parts[9] == "1";
                return o;
            }
            set
            {
                string B(bool b) => b ? "1" : "0";
                Set("Generator", string.Join(";", B(value.Words), value.Length, B(value.Lower), B(value.Upper), B(value.Digits), B(value.Symbols),
                    B(value.NoLookAlikes), value.WordCount, B(value.CapitalWords), B(value.AddNumber)));
            }
        }
    }
}
