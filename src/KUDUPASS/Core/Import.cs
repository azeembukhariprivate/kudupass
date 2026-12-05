// Bringing passwords in from other apps' exported files (CSV): Chrome, Edge, Firefox, Bitwarden, KeePass and KeePassXC,
// 1Password, LastPass, KUDUBROWSE and others, by their column names.
// lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Kudupass.Core
{
    /// <summary>What bringing in a file did.</summary>
    public sealed class ImportResult
    {
        public int Added { get; set; }
        /// <summary>Already in the list (the same site, name and password).</summary>
        public int AlreadyThere { get; set; }
        /// <summary>Rows with nothing to keep.</summary>
        public int Empty { get; set; }
    }

    public static class Import
    {
        // Column names used by each app (in lower case).
        private static readonly string[] TitleNames = { "name", "title", "account", "item name" };
        private static readonly string[] UrlNames = { "url", "login_uri", "website", "origin", "uri", "web site", "login url", "address" };
        private static readonly string[] UserNames = { "username", "login_username", "user name", "user", "login", "login name", "email", "e-mail" };
        private static readonly string[] PasswordNames = { "password", "login_password", "pass" };
        private static readonly string[] NotesNames = { "note", "notes", "extra", "comments", "comment" };
        private static readonly string[] CodeNames = { "totp", "login_totp", "otpauth", "otp", "one-time password", "2fa" };
        private static readonly string[] FolderNames = { "folder", "group", "grouping", "category" };
        private static readonly string[] FavouriteNames = { "favorite", "favourite", "fav" };
        private static readonly string[] TypeNames = { "type" };

        /// <summary>Reads an exported passwords file into new logins and notes.</summary>
        public static List<Entry> ReadCsv(string text, DateTime nowUtc)
        {
            var rows = ParseCsv(text);
            var list = new List<Entry>();
            if (rows.Count == 0) return list;
            var header = rows[0].Select(h => h.Trim().Trim('"').ToLowerInvariant()).ToList();
            int Col(string[] names) { foreach (var n in names) { var i = header.IndexOf(n); if (i >= 0) return i; } return -1; }
            int title = Col(TitleNames), url = Col(UrlNames), user = Col(UserNames), pass = Col(PasswordNames), notes = Col(NotesNames),
                code = Col(CodeNames), folder = Col(FolderNames), fav = Col(FavouriteNames), type = Col(TypeNames);
            if (pass < 0 && notes < 0)
                throw new InvalidDataException(Lang.T("This file doesn't have the columns of a passwords file (such as name, url, username and password)."));
            foreach (var r in rows.Skip(1))
            {
                string Get(int i) => i >= 0 && i < r.Count ? r[i].Trim() : string.Empty;
                var e = new Entry { Created = nowUtc, Modified = nowUtc };
                var kind = Get(type).ToLowerInvariant();
                e.Kind = kind == "note" || kind == "securenote" || kind == "secure note" ? EntryKind.Note : EntryKind.Login;
                e.Title = Get(title);
                e.Url = Get(url);
                e.UserName = Get(user);
                e.Password = r.Count > pass && pass >= 0 ? r[pass] : string.Empty; // passwords exactly as they are, spaces too
                e.Notes = Get(notes);
                e.CodeKey = Get(code);
                e.Folder = Get(folder);
                var f = Get(fav).ToLowerInvariant();
                e.Favourite = f == "1" || f == "true" || f == "yes";
                if (e.Kind == EntryKind.Login && e.Password.Length == 0 && e.UserName.Length == 0 && e.Url.Length == 0)
                {
                    if (e.Notes.Length == 0) continue;
                    e.Kind = EntryKind.Note; // only words: a note (such as a card saved by another app)
                }
                if (e.Kind == EntryKind.Note && e.Notes.Length == 0 && e.Title.Length == 0) continue;
                if (e.Title.Length == 0) e.Title = Sites.Host(e.Url);
                list.Add(e);
            }
            return list;
        }

        /// <summary>Adds what was read, leaving out what's already in the list.</summary>
        public static ImportResult AddTo(VaultData data, IEnumerable<Entry> entries)
        {
            var result = new ImportResult();
            string Key(Entry e) => string.Join("\u0001", Sites.Host(e.Url), e.UserName, e.Password, e.Kind == EntryKind.Note ? e.Title + e.Notes : string.Empty);
            var there = new HashSet<string>(data.Live.Select(Key), StringComparer.Ordinal);
            foreach (var e in entries)
            {
                if (!there.Add(Key(e))) { result.AlreadyThere++; continue; }
                data.Entries.Add(e);
                result.Added++;
            }
            return result;
        }

        /// <summary>Comma-separated values with "quoted, fields" and "" for a quote inside one; rows end at line breaks outside quotes.</summary>
        public static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var field = new StringBuilder();
            var quoted = false;
            text = (text ?? string.Empty).TrimStart('﻿');
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else quoted = false;
                    }
                    else field.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(field.ToString());
                    field.Clear();
                    if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                    row = new List<string>();
                }
                else field.Append(c);
            }
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
            }
            return rows;
        }
    }
}
