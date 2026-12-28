using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace KlimaMonsterCistic.Core
{
    /// <summary>
    /// Člověk, který u počítače sedí. Nemusí to být účet, pod kterým aplikace běží:
    /// běžný uživatel mohl na dotaz Windows zadat heslo jiného správce a týdenní údržba
    /// běží jako SYSTEM. Čistit se má vždy profil toho, kdo počítač používá.
    /// </summary>
    internal sealed class TargetUser
    {
        public string Sid { get; }
        public string ProfilePath { get; }
        public bool IsCurrentAccount { get; }
        public string LocalAppData => Path.Combine(ProfilePath, "AppData", "Local");
        public string RoamingAppData => Path.Combine(ProfilePath, "AppData", "Roaming");

        internal TargetUser(string sid, string profilePath, bool isCurrentAccount)
        {
            Sid = sid;
            ProfilePath = profilePath;
            IsCurrentAccount = isCurrentAccount;
        }

        /// <summary>Úplná cesta ke klíči v registru daného uživatele.</summary>
        public string RegistryPath(string subKey) => @"HKEY_USERS\" + Sid + @"\" + subKey;

        /// <summary>Vrátí null, když není nikdo přihlášený (jen u běhu pod účtem SYSTEM).</summary>
        public static TargetUser Detect()
        {
            SecurityIdentifier current;
            using (var identity = WindowsIdentity.GetCurrent()) current = identity.User;

            var sid = SessionUserSid();
            if (sid == null)
            {
                if (current.IsWellKnown(WellKnownSidType.LocalSystemSid)) return null;
                sid = current;
            }

            using (var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid.Value))
            {
                var profile = key?.GetValue("ProfileImagePath") as string;
                if (string.IsNullOrEmpty(profile) || !Directory.Exists(profile)) return null;
                return new TargetUser(sid.Value, profile, sid.Equals(current));
            }
        }

        private static SecurityIdentifier SessionUserSid()
        {
            int session;
            using (var self = System.Diagnostics.Process.GetCurrentProcess()) session = self.SessionId;
            if (session == 0) session = unchecked((int)WTSGetActiveConsoleSessionId());

            var name = QuerySession(session, WtsUserName);
            if (string.IsNullOrEmpty(name)) return null;
            var domain = QuerySession(session, WtsDomainName);
            try
            {
                return (SecurityIdentifier)new NTAccount(domain, name).Translate(typeof(SecurityIdentifier));
            }
            catch (IdentityNotMappedException)
            {
                return null;
            }
        }

        private static string QuerySession(int session, int infoClass)
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, session, infoClass, out var buffer, out _)) return null;
            try { return Marshal.PtrToStringUni(buffer); }
            finally { WTSFreeMemory(buffer); }
        }

        private const int WtsUserName = 5;
        private const int WtsDomainName = 7;

        [DllImport("kernel32.dll")]
        private static extern uint WTSGetActiveConsoleSessionId();

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WTSQuerySessionInformation(
            IntPtr server, int session, int infoClass, out IntPtr buffer, out int bytes);

        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr memory);
    }
}
