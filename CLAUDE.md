# KUDUPASS

A password manager for Windows with no account and no server: logins, sign-in codes, cards and notes in one locked file.
Part of the KUDU family of free, open-source (MIT) Windows apps by Azeem Bukhari.

## Working with Azeem (the owner)

- **Branches:** work on `main` and push to `main`. Ask before creating any other branch.
- **New features:** first say what you understood, and ask your doubts and suggestions, one question at a time.
  Only start building when Azeem says "build".
- **Look:** keep the app's current look. No redesigns unless asked.
- **About window credit:** "Made by Azeem, with Claude and ♥" (the heart in the accent colour). Keep it.
- **Commits:** author `Azeem Bukhari <12558389+azeembukhariprivate@users.noreply.github.com>`. Clear messages that say
  what changed and why. Don't put AI model names or versions in commits, code or docs.
- **Words:** the app's text, README and release notes use plain everyday words, not technical jargon.
- **Before pushing:** build and run the tests locally, and re-read the diff. After pushing, watch the GitHub Actions
  build until it's green; fix failures, never skip or disable a test to get green.

## How the app is built

- .NET Framework 4.8 WPF app. The screens are built in C# (no XAML compiler); the themes (`Themes/Light.xaml`,
  `Dark.xaml`, `Styles.xaml`) are XAML loaded at startup as embedded resources, using resource keys such as `Accent`,
  `Text`, `SurfaceBg`. Use the helpers in `Controls/Ui.cs` and existing keys rather than hard-coded colours.
- It builds with the plain .NET SDK on any OS (Microsoft.NETFramework.ReferenceAssemblies); it runs on Windows 10/11.
- Logic that doesn't need Windows lives in `Core/` and is tested by `tests/KUDUPASS.Tests` (a .NET 8 console program).
- `KUDUPASS.exe --self-test` drives the real app on Windows with its own settings key (`Software\KUDUPASS\SelfTest`)
  and Windows Hello folder (GitHub Actions runs it, keeping screenshots as a build download). Add a self-test step for
  new screens and features.
- Settings live in `HKEY_CURRENT_USER\Software\KUDUPASS`; a portable copy (1.2: `KUDUPASS.portable` next to the exe, put
  in the portable zip by the workflow) keeps them in `Data\settings.txt` and its files in `Data\` (shared
  `Core/Portable.cs`: `SettingsStore`, `Portable.Place`; its first start brings this PC's settings and files, leaving
  out `AppInfo.PortableLeaveOut`: Windows Hello's locked keys, which belong to this PC (`Hello.Folder` stays in
  %LocalAppData%)). The Inno Setup installer (`installer/KUDUPASS.iss`) installs per user, without administrator rights,
  and makes `.kudupass` files open in KUDUPASS.
- Packages are pinned by checksum (`packages.lock.json`, locked mode in CI).

```
dotnet run --project tests/KUDUPASS.Tests -c Release
dotnet build src/KUDUPASS/KUDUPASS.csproj -c Release -o out/KUDUPASS
out\KUDUPASS\KUDUPASS.exe --self-test        (Windows only)
```

## Safety rules

- All encryption is libsodium's (`Core/Sodium.cs`: 1.0.22 from its NuGet package, the DLL for the PC's processor loaded
  from `libsodium\<x64|arm64|x86>`). Never write our own encryption, and never weaken the file's settings.
- Nothing about the user is ever sent anywhere. The internet is used only for the update check and the leak check the
  user asks for (k-anonymity: the first 5 characters of the SHA-1, with padding; the answers kept in memory only).
- Secrets never go into logs, the clipboard history, settings or the self-test's screenshots of real data. Keys are
  wiped after use where .NET allows (`Sodium.Wipe`).
- A file that fails any check is refused, never half read. Saving writes a new file and swaps it in, after keeping a
  spare copy.

## The file (`Core/VaultFile.cs`, `VaultStore.cs`)

- Layout in the comment at the top of `VaultFile.cs`: "KUDUPASS", format, Argon2id passes and memory, salt, flags,
  the file key locked twice (XChaCha20-Poly1305): with the master password's key (Argon2id, then BLAKE2b with the key
  file when there is one) and with the emergency key (256 random bits, printed in groups on the emergency sheet,
  `Core/EmergencyKey.cs`). Then the list (`VaultData`, JSON) locked with the file key; bytes 0-207 are checked with it.
- A new master password (`ChangePassword`) keeps the emergency lock, so the sheet keeps working; `NewEmergencyKey` makes
  a new one. Spare copies (`KUDUPASS spare copies` next to the file, 10, at most one an hour) are locked again on a
  change.
- Two PCs: `VaultStore.Reload`/`Save` join changes by entry id and time (`VaultData.Merge`; things deleted for good are
  remembered in `Gone` for a year). A file changed elsewhere with another master password: our changes are saved next to it as a copy
  (`SavedAsCopy`).
- Windows Hello (`Core/QuickUnlock.cs`, `Views/Hello.cs`): Windows Hello's signature of a challenge made from the
  file's salt locks the master password's key, kept DPAPI-protected in `%LocalAppData%\KUDUPASS\Hello`.

## Other parts

- `Core/Import.cs` (CSV from the browsers and password apps; a row with only notes becomes a note), `Core/Export.cs`
  (KeePass KDBX 4 with Argon2id and ChaCha20, checked by hand with pykeepass; set `KUDUPASS_KEEP_KDBX` to a path
  when running the tests to keep a copy; and CSV), `Core/SignInCodes.cs` (RFC 6238), `Core/Generator.cs` (EFF word list in
  `Assets/words.txt`), `Core/Strength.cs`, `Core/PasswordCheck.cs`, `Core/LeakCheck.cs`, `Core/Sites.cs`.
- Word list check (1.3): `Core/WordList.cs` (`PlainWords`: a password in lower case, without numbers and symbols at its
  ends, with look-alikes turned back (1 as i and as l), 4 letters or more; `Check`: the list read once, a line at a
  time, only lines of a length that could match looked at; `Exact` when a line is the password, `Close` when it is one
  of its plain words, any case). `PasswordCheckView.CheckWordList` reads it in the background (progress, Stop); the
  result (`PasswordIssue.InWordList`, `CheckedLogin.ListMatch`) is kept in memory while the file is open, like leaks.
- Views: `MainWindow` (Start: welcome, unlock, new file, emergency sheet; List: the items and details), `EntryEditor`,
  `GeneratorWindow`, `PasswordCheckView`, `SettingsWindow`, `EmergencySheet` (printed black on white),
  `AutoType` (SendInput as Unicode letters; never into KUDUPASS, the desktop or the taskbar), `AutoLock` (idle time,
  Windows locked, sleep), `SecretClipboard` (out of clipboard history and cloud clipboard, cleared after 30 s).
- Command line for scripts (1.1): `Core/Commands.cs` (`--generate`: `Options` turns the command line into
  `GeneratorOptions`; characters with `--length`, `--no-symbols/digits/upper/lower`, `--look-alikes`, or `--passphrase`
  with `--words`, `--separator`, `--lowercase`, `--no-number`; `--count`, `--strength`). It never opens a password file
  and takes no password. Exit 0 done, 2 wrong command line, 3 couldn't. Built on the shared `ScriptArgs`/`ScriptOutput`
  (kudu-common's `Core/Scripting.cs`); `Program.Main` runs it before libsodium's start-up message box. `cli/` is
  kudu-common's console helper, built in the workflow as `KUDUPASS.com` and tried from PowerShell and a batch file.
  Output stays in English.

## Other languages

The shared `Lang`/`LangUi` (kudu-common) put each window into the chosen language as it's shown. Texts built in code
call `Lang.T` on whole sentences; files marked "lang.py: only Lang.T texts" are listed by their `Lang.T` texts only.
Texts are in `src/KUDUPASS/Lang/<code>.txt`, made and checked with kudu-common's `tools/lang.py`; when adding or
changing a text, add it to every language file (`tools/lang.py check ../kudupass`). Azeem checks the Malayalam.

## Shared code (kudu-common)

The files listed in `.kudu-common` (the look and controls in `Controls/`, `Core/Admin.cs`, `AppInfo.cs`, `Args.cs`,
`ThemeManager.cs`, `Unelevated.cs`, `UpdateChecker.cs`, `Views/Dialogs.cs`, `Views/Screenshots.cs`, ...) are copied from
[kudu-common](https://github.com/azeembukhariprivate/kudu-common) and start with a comment saying so.
**Don't edit them here**: change them in kudu-common, then run `python sync.py ../kudupass` there and commit both repos.
The build fails when a copy differs from kudu-common. App-specific details go in `Core/AppDetails.cs`.

## Releasing

1. Raise `<Version>` in `src/KUDUPASS/KUDUPASS.csproj` (and `MyAppVersion` in `installer/KUDUPASS.iss`).
2. Commit and push to `main`.
3. GitHub Actions (`.github/workflows/build.yml`, Windows) tests and builds the app. When no release exists yet for that
   version it creates the `v` tag and publishes the installer and portable zip on the Releases page, plus a copy named
   `KUDUPASS-setup.exe` that the README's download button links to (`releases/latest/download/KUDUPASS-setup.exe`).
   Pushes that keep the same version only build.
