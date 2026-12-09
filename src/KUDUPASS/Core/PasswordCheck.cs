// The password check: logins whose password is weak, used for more than one login, not changed for a long time, or
// (when the user asks) found in leaks or in a word list.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Kudupass.Core
{
    /// <summary>What can be wrong with a login's password.</summary>
    [Flags]
    public enum PasswordIssue { None = 0, Weak = 1, Reused = 2, Old = 4, Leaked = 8, InWordList = 16 }

    /// <summary>One login and what's wrong with its password.</summary>
    public sealed class CheckedLogin
    {
        public Entry Entry { get; set; }
        public PasswordIssue Issues { get; set; }
        /// <summary>How many other logins use the same password.</summary>
        public int SameAs { get; set; }
        /// <summary>How many times the password was seen in leaks (when checked).</summary>
        public int LeakCount { get; set; }
        /// <summary>How the password was found in the word list (when checked).</summary>
        public WordMatch ListMatch { get; set; }
    }

    /// <summary>Looks through the logins.</summary>
    public static class PasswordCheck
    {
        /// <summary>A password not changed for this long counts as old.</summary>
        public static readonly TimeSpan OldAfter = TimeSpan.FromDays(3 * 365);

        /// <summary>
        /// Every login with a password and something wrong with it, worst first. <paramref name="leaks"/> gives the leak
        /// count for a password (or null when it wasn't looked up); <paramref name="wordList"/> how it was found in a word
        /// list (or null when no list was checked).
        /// </summary>
        public static List<CheckedLogin> Run(VaultData data, DateTime nowUtc, Func<string, int?> leaks = null, Func<string, WordMatch> wordList = null)
        {
            var logins = data.Live.Where(e => e.Kind == EntryKind.Login && e.Password.Length > 0).ToList();
            var uses = logins.GroupBy(e => e.Password, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            var list = new List<CheckedLogin>();
            foreach (var e in logins)
            {
                var c = new CheckedLogin { Entry = e, SameAs = uses[e.Password] - 1 };
                if (Strength.Level(e.Password) <= StrengthLevel.Weak) c.Issues |= PasswordIssue.Weak;
                if (c.SameAs > 0) c.Issues |= PasswordIssue.Reused;
                if (nowUtc - PasswordSince(e) > OldAfter) c.Issues |= PasswordIssue.Old;
                var leaked = leaks?.Invoke(e.Password);
                if (leaked > 0)
                {
                    c.Issues |= PasswordIssue.Leaked;
                    c.LeakCount = leaked.Value;
                }
                var inList = wordList?.Invoke(e.Password) ?? WordMatch.None;
                if (inList != WordMatch.None)
                {
                    c.Issues |= PasswordIssue.InWordList;
                    c.ListMatch = inList;
                }
                if (c.Issues != PasswordIssue.None) list.Add(c);
            }
            return list.OrderByDescending(c => (c.Issues & PasswordIssue.Leaked) != 0)
                .ThenByDescending(c => c.ListMatch)
                .ThenByDescending(c => (c.Issues & PasswordIssue.Weak) != 0)
                .ThenByDescending(c => (c.Issues & PasswordIssue.Reused) != 0)
                .ThenBy(c => c.Entry.Shown, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>When the login's password was set (its last change, else when the login was made).</summary>
        public static DateTime PasswordSince(Entry e) => e.History.Count > 0 ? e.History.Max(h => h.Until) : e.Created;
    }
}
