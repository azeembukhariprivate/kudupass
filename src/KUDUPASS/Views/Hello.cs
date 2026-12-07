// Windows Hello quick unlock (off until switched on, per file): Windows Hello on this PC makes a key that stays in the
// PC's security chip; its signature of the file's challenge unlocks the master password's key, kept in
// %LocalAppData%\KUDUPASS\Hello, also locked to this Windows user. A new master password turns it off by itself.
// lang.py: only Lang.T texts
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Kudupass.Core;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;

namespace Kudupass.Views
{
    /// <summary>Unlocking with a face, a fingerprint or a PIN.</summary>
    public static class Hello
    {
        /// <summary>The name of KUDUPASS's key in Windows Hello.</summary>
        private const string KeyName = "KUDUPASS";
        /// <summary>Where the locked keys are kept (the self-test uses its own folder). They belong to this PC, so a portable
        /// copy keeps them here too, and never takes them along.</summary>
        public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KUDUPASS", "Hello");

        /// <summary>The kept key's file for a password file.</summary>
        private static string FileFor(string path)
        {
            using (var sha = SHA256.Create())
            {
                var id = sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToLowerInvariant()));
                return Path.Combine(Folder, string.Concat(id.Take(12).Select(b => b.ToString("x2"))) + ".bin");
            }
        }

        /// <summary>True when Windows Hello is switched on for this file.</summary>
        public static bool IsOn(string path) => File.Exists(FileFor(path));

        /// <summary>True when this PC has Windows Hello set up.</summary>
        public static async Task<bool> IsAvailable()
        {
            try
            {
                return await KeyCredentialManager.IsSupportedAsync();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                return false; // Windows too old, or the service missing
            }
        }

        /// <summary>Switches it on for the open file (Windows asks for the face, finger or PIN). Returns a problem, or null.</summary>
        public static async Task<string> TurnOn(VaultStore store)
        {
            if (store?.Keys?.PasswordKey == null) return Lang.T("Choose a new master password first.");
            if (!await IsAvailable()) return Lang.T("Windows Hello isn't set up on this PC. Set it up in Windows' Settings › Accounts › Sign-in options.");
            var made = await KeyCredentialManager.RequestCreateAsync(KeyName, KeyCredentialCreationOption.FailIfExists);
            if (made.Status == KeyCredentialStatus.CredentialAlreadyExists) made = await KeyCredentialManager.OpenAsync(KeyName);
            if (made.Status != KeyCredentialStatus.Success) return Problem(made.Status);
            var salt = VaultFile.SaltOf(store.Keys.Header);
            var signature = await Sign(made.Credential, salt);
            if (signature == null) return Lang.T("Windows Hello didn't confirm it was you.");
            var locked = QuickUnlock.Lock(store.Keys.PasswordKey.Bytes, salt, signature);
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(FileFor(store.Path), ProtectedData.Protect(locked, Entropy, DataProtectionScope.CurrentUser));
            return null;
        }

        /// <summary>Switches it off for a file.</summary>
        public static void TurnOff(string path)
        {
            try { File.Delete(FileFor(path)); }
            catch (IOException) { /* in use: tried again next time */ }
        }

        /// <summary>
        /// Keeps it working after the master password changed in KUDUPASS on this PC (the kept key is made again,
        /// Windows asks once more). Turns it off when that fails.
        /// </summary>
        public static async Task Renew(VaultStore store)
        {
            if (!IsOn(store.Path)) return;
            if (await TurnOn(store) != null) TurnOff(store.Path);
        }

        /// <summary>
        /// Opens the file with Windows Hello. Null when it couldn't (cancelled, or the master password was changed: then
        /// it's turned off and the password is asked for).
        /// </summary>
        public static async Task<VaultStore> Open(string path)
        {
            var kept = FileFor(path);
            if (!File.Exists(kept)) return null;
            byte[] stored;
            try
            {
                stored = ProtectedData.Unprotect(File.ReadAllBytes(kept), Entropy, DataProtectionScope.CurrentUser);
            }
            catch (CryptographicException)
            {
                TurnOff(path); // made by another Windows user, or Windows was set up again
                return null;
            }
            var header = File.ReadAllBytes(path);
            var salt = VaultFile.SaltOf(VaultFile.Check(header));
            var opened = await KeyCredentialManager.OpenAsync(KeyName);
            if (opened.Status != KeyCredentialStatus.Success) return null;
            var signature = await Sign(opened.Credential, salt);
            if (signature == null) return null;
            var key = QuickUnlock.Unlock(stored, salt, signature);
            if (key == null)
            {
                TurnOff(path);
                return null;
            }
            try
            {
                return VaultStore.OpenWithPasswordKey(path, key);
            }
            catch (VaultOpenException ex) when (ex.Problem == OpenProblem.WrongPassword)
            {
                TurnOff(path);
                return null;
            }
            finally
            {
                Sodium.Wipe(key);
            }
        }

        /// <summary>Windows Hello's signature of the file's challenge (Windows asks for the face, finger or PIN).</summary>
        private static async Task<byte[]> Sign(KeyCredential credential, byte[] salt)
        {
            var signed = await credential.RequestSignAsync(CryptographicBuffer.CreateFromByteArray(QuickUnlock.Challenge(salt)));
            if (signed.Status != KeyCredentialStatus.Success) return null;
            CryptographicBuffer.CopyToByteArray(signed.Result, out var bytes);
            return bytes;
        }

        private static string Problem(KeyCredentialStatus status) =>
            status == KeyCredentialStatus.UserCanceled ? Lang.T("Windows Hello was cancelled.")
            : status == KeyCredentialStatus.NotFound ? Lang.T("Windows Hello isn't set up on this PC. Set it up in Windows' Settings › Accounts › Sign-in options.")
            : Lang.T("Windows Hello didn't work: {0}", status.ToString());

        private static readonly byte[] Entropy = Encoding.ASCII.GetBytes("KUDUPASS Windows Hello");
    }
}
