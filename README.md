<p align="center">
  <img src="docs/logo-512.png" alt="KUDUPASS logo" width="128">
</p>

<h1 align="center">KUDUPASS</h1>

<p align="center">Your passwords, locked on your own PC: a password manager for Windows with no account and no server. Free and open source.</p>

<p align="center">
  <a href="https://github.com/azeembukhariprivate/kudupass/releases/latest/download/KUDUPASS-setup.exe"><img src="https://img.shields.io/badge/Download-KUDUPASS%20for%20Windows-2ea44f?style=for-the-badge" alt="Download KUDUPASS for Windows"></a>
  <br>
  <sub>The installer for Windows 10 and 11, always the latest version · <a href="https://github.com/azeembukhariprivate/kudupass/releases/latest">portable zip and what's new</a></sub>
</p>

<p align="center">
  <img src="docs/screenshot-1.png" alt="KUDUPASS showing a login with its password, sign-in code and website, and the list of items on the left" width="820">
</p>

---

## Features

- **One file, locked**: your passwords, sign-in codes, cards and notes are kept in one `.kudupass` file, locked with a
  master password only you know. Keep it in your OneDrive folder (or any folder kept in step) to have it on all your
  PCs; changes made on two PCs at once are joined, not lost.
- **Logins, cards and notes**, in folders, with favourites, search (Ctrl+F) and a Deleted list that keeps things for
  30 days. Changing a password keeps the old ones, with the dates they were used.
- **Sign-in codes**: the 6-digit codes for two-step sign-in, shown next to the login, from the setup key the website
  gives you.
- **Password maker**: random letters, numbers and symbols, or random words that are easy to type.
- **Password check**: weak passwords, ones used more than once, ones not changed for three years, and (only if you ask)
  ones found in leaks of other websites. For that, only the first 5 characters of a scrambled form of each password are
  sent to the Have I Been Pwned service; your passwords never are.
- **Check against a word list** (1.3): pick a list of common or leaked passwords on your PC (a text file with one per
  line, of any size) and see which of your passwords an attacker would guess first: ones in the list as they are, and
  list words with small changes, the kind attackers' tools try: capitals, numbers or symbols added, look-alike letters
  such as 0 for o. It all happens on your PC; nothing is sent and nothing is kept.
- **Copying is careful**: a copied password is kept out of Windows' clipboard history and the clipboard shared with
  your other devices, and taken off the clipboard after 30 seconds.
- **Type it in**: KUDUPASS steps aside and types the user name, Tab, the password and Enter into the window you were
  in, for programs and sites where copying is awkward.
- **Locks itself**: after 5 minutes without use (you choose), when Windows is locked and before the PC sleeps.
- **Windows Hello** (off until you switch it on): open the file with your face, fingerprint or Windows PIN on this PC.
  The master password is still needed on other PCs and after it's changed.
- **Emergency sheet**: when you make a file, KUDUPASS gives you a key to print or write down. If you ever forget the
  master password, that key opens the file and lets you choose a new one. Nobody else has it, not even KUDUPASS.
- **Spare copies**: the last 10 versions of the file are kept next to it, locked like it, and you can go back to any
  of them.
- **A key file too**, if you like: a file (on a USB stick, say) that's needed as well as the master password.
- **Bring your passwords in** from Chrome, Edge, Firefox, Bitwarden, KeePass, KeePassXC, LastPass or 1Password (their
  CSV files). **Take them out** whenever you like: a copy for KeePass (`.kdbx`, locked with a password of its own) or
  a CSV file.
- **For scripts**: `kudupass --generate` makes new passwords or passphrases without a window (see
  [Command line](#command-line-for-scripts)). It never opens a password file.
- **In your language**: English, Malayalam (മലയാളം), Hindi (हिन्दी), Tamil (தமிழ்), Spanish, French, German and Arabic
  (with the windows mirrored for right-to-left). KUDUPASS starts in the same language as Windows when it has it;
  choose another in Settings.
- Light and dark themes, following Windows.

## Command line, for scripts

`KUDUPASS.com`, next to `KUDUPASS.exe`, makes new passwords without opening a window, one a line, with the same
password maker as the app, so a script can set up a new account or a service with a strong password. In a console,
typing `kudupass` in its folder finds it first (installed: `"%LOCALAPPDATA%\Programs\KUDUPASS\kudupass"`). The
command line never opens your password file, and never takes a password.

```
kudupass --generate                                     a password of 20 characters
kudupass --generate --length 32 --no-symbols --count 5  five of 32 letters and digits
kudupass --generate --passphrase --words 6              six random words, like Crust-Mango7-Ladle-...
kudupass --generate --passphrase --strength             a passphrase, then how strong it is
kudupass --help                                         every option
```

The exit code is 0 when done, 2 when the command line was wrong and 3 when it couldn't be done. What it prints is in
English, whatever language KUDUPASS is in, so scripts can read it.

## How it keeps your passwords safe

- The file is locked with **XChaCha20-Poly1305**, with a random 256-bit key.
- Your master password is turned into the key with **Argon2id** (3 passes over 256 MB of memory), which makes every
  guess slow and costly, even on special hardware.
- Both come from **libsodium**, a widely used and well-checked encryption library; KUDUPASS doesn't make its own.
- **Already safe against future quantum computers.** Quantum computers are expected to break the kind of encryption
  that lets strangers lock messages for each other (used by websites and email), not the kind that locks a file with
  your own key. Every part of the KUDUPASS file (the 256-bit lock, Argon2id and the checks) is of that second kind, so
  a quantum computer would gain little against it. The thing that matters most stays the same: a strong master
  password.
- Every part of the file is checked when it's opened, so a damaged or changed file is noticed, never half read.
- Nothing is ever sent anywhere: no account, no server, no tracking. The only times KUDUPASS goes online are the
  optional leak check and the check for a new version, which asks GitHub for the latest version number only.

KUDUPASS is new and hasn't had an outside security review yet. Keep your emergency sheet safe, and keep your old
password manager until you're happy with it.

## Download

**[Download the installer](https://github.com/azeembukhariprivate/kudupass/releases/latest/download/KUDUPASS-setup.exe)** (`KUDUPASS-setup.exe`, always the latest version), or get any of these from the [Releases page](https://github.com/azeembukhariprivate/kudupass/releases/latest):

- `KUDUPASS-x.y.z-setup.exe` installs KUDUPASS for your Windows account (no administrator rights needed).
- `KUDUPASS-x.y.z-portable.zip` runs without installing: unzip it anywhere (a USB stick, say) and open `KUDUPASS.exe`. It keeps its settings and everything it saves in a `Data` folder next to it, so nothing is left on the PC. The first time, it brings along the settings and files KUDUPASS already has on that PC. Unlocking with Windows Hello belongs to the PC it was turned on for, so it stays on that PC and isn't taken along. (Delete `KUDUPASS.portable` to have it use Windows' usual places instead.)

Requires Windows 10 or 11 (the .NET Framework 4.8 it uses is already part of Windows).

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) (8 or later). The screens are built in C# and the themes
are loaded at startup, so the project builds with `dotnet` on any operating system; the app itself runs on Windows.

```
dotnet run --project tests/KUDUPASS.Tests -c Release
dotnet build src/KUDUPASS/KUDUPASS.csproj -c Release -o out/KUDUPASS
out\KUDUPASS\KUDUPASS.exe --self-test
```

The tests check the encryption against answers worked out with other, separate libraries, the password file and
everything it refuses (wrong passwords, damaged or changed files), saving with spare copies, joining two PCs' changes,
the emergency key, the password maker, strength and checks, sign-in codes (against the standard's own examples),
bringing passwords in and the KeePass and CSV copies, and the language files. `--self-test` makes a new password file
and uses every screen (adding, changing, copying, the password check, the password maker, settings, locking and
unlocking, a new master password, the emergency sheet) in both themes and several languages, writes `self-test.log`
and exits. To build the installer, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and compile
`installer/KUDUPASS.iss`.

### Shared code

Some files (the look, dialogs, the update check, administrator helpers) are shared by the KUDU apps and come from
[kudu-common](https://github.com/azeembukhariprivate/kudu-common); each starts with a comment saying so, and `.kudu-common`
lists them. You don't need kudu-common to build this app, but change those files there, not here: the build checks that
they match.

## Publishing a new version

1. Change `<Version>` in `src/KUDUPASS/KUDUPASS.csproj` (and `MyAppVersion` in `installer/KUDUPASS.iss`).
2. Commit and push to `main`.
3. GitHub Actions tests and builds the app. When no release exists yet for that version, it creates the `v` tag and publishes the installer and portable zip on the Releases page. Pushes that keep the same version only build.

## License

[MIT](LICENSE). See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

The names and logos aren't part of the licence: a changed copy needs a name and logo of its own. See [TRADEMARKS.md](TRADEMARKS.md).
