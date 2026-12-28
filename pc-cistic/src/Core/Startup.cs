using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KlimaMonsterCistic.Core
{
    internal sealed class StartupItem
    {
        public string Name;
        public string Command;
        public string ValueName;
        /// <summary>Klíč, do kterého zapisuje i Správce úloh, když tam položku vypnete.</summary>
        public string ApprovedKey;
        public bool Recommended;
    }

    internal static class Startup
    {
        private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Run32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        private const string Machine = @"HKEY_LOCAL_MACHINE\";

        // Programy, které se spustí samy, až je člověk opravdu otevře. Záměrně tu nejsou
        // antiviry, ovladače, zálohování (OneDrive…) ani komunikace (Teams, WhatsApp…).
        private static readonly Regex NotNeeded = new Regex(
            @"\\(Spotify|SpotifyWebHelper|steam|EpicGamesLauncher|GalaxyClient|EADesktop|EALauncher|Origin|Battle\.net|" +
            @"RiotClientServices|upc|UbisoftConnect|Overwolf|OverwolfLauncher|iTunesHelper|QTTask|jusched|" +
            @"AdobeGCInvokerUtility|AAMUpdateStartupUtility|reader_sl|AcroTray|CCleaner(64)?|uTorrent|BitTorrent|" +
            @"browser_assistant|OneLaunch|WaveBrowser)\.exe|--no-startup-window|--win-session-start",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static List<StartupItem> Load(TargetUser user)
        {
            var items = new List<StartupItem>();
            AddRun(items, Machine + Run, Machine + Approved + "Run");
            AddRun(items, Machine + Run32, Machine + Approved + "Run32");
            AddFolder(items, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
                Machine + Approved + "StartupFolder");
            if (user != null)
            {
                AddRun(items, user.RegistryPath(Run), user.RegistryPath(Approved + "Run"));
                AddFolder(items, Path.Combine(user.RoamingAppData, @"Microsoft\Windows\Start Menu\Programs\Startup"),
                    user.RegistryPath(Approved + "StartupFolder"));
            }
            return items.OrderByDescending(i => i.Recommended)
                .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static void AddRun(List<StartupItem> items, string runKey, string approvedKey)
        {
            using (var key = UndoStore.Open(runKey, false))
            {
                if (key == null) return;
                foreach (var name in key.GetValueNames())
                {
                    var command = key.GetValue(name) as string;
                    if (string.IsNullOrWhiteSpace(command) || name.Length == 0) continue;
                    Add(items, name, Description(command) ?? name, command, approvedKey);
                }
            }
        }

        private static void AddFolder(List<StartupItem> items, string folder, string approvedKey)
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.GetFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                Add(items, name, Path.GetFileNameWithoutExtension(name), file, approvedKey);
            }
        }

        private static void Add(List<StartupItem> items, string valueName, string name, string command, string approvedKey)
        {
            using (var key = UndoStore.Open(approvedKey, false))
            {
                if (key?.GetValue(valueName) is byte[] state && IsDisabled(state)) return;
            }
            items.Add(new StartupItem
            {
                Name = name, Command = command, ValueName = valueName,
                ApprovedKey = approvedKey, Recommended = IsNotNeeded(command),
            });
        }

        internal static bool IsNotNeeded(string command) => NotNeeded.IsMatch(command);

        internal static bool IsDisabled(byte[] state) => state.Length > 0 && (state[0] & 1) == 1;

        internal static byte[] DisabledState(DateTime nowUtc)
        {
            var state = new byte[12];
            state[0] = 3;
            BitConverter.GetBytes(nowUtc.ToFileTimeUtc()).CopyTo(state, 4);
            return state;
        }

        private static string Description(string command)
        {
            try
            {
                CommandLine.Split(Environment.ExpandEnvironmentVariables(command), out var exe, out _);
                if (!File.Exists(exe)) return null;
                // Položky spouštěné přes rundll32 a podobné by se jinak jmenovaly všechny stejně.
                if (exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return null;
                var text = FileVersionInfo.GetVersionInfo(exe).FileDescription;
                return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            }
            catch (Exception e) when (SafeDelete.IsFileError(e) || e is ArgumentException || e is NotSupportedException)
            {
                return null;
            }
        }

        public static StepResult Disable(StepContext context, IReadOnlyCollection<StartupItem> items)
        {
            var result = new StepResult();
            foreach (var item in items)
            {
                context.Undo.SetRegistry(item.ApprovedKey, item.ValueName, DisabledState(DateTime.UtcNow), RegistryValueKind.Binary);
                result.Details.Add("Vypnuto po startu: " + item.Name);
            }
            result.Summary = "Po startu Windows se už samo nespustí: " +
                Format.Count(items.Count, "program", "programy", "programů") + ".";
            return result;
        }
    }

    internal static class CommandLine
    {
        /// <summary>Oddělí program od parametrů, i když cesta s mezerami není v uvozovkách.</summary>
        public static void Split(string command, out string exe, out string args)
        {
            command = command.Trim();
            if (command.StartsWith("\"", StringComparison.Ordinal))
            {
                var end = command.IndexOf('"', 1);
                if (end < 0) end = command.Length;
                exe = command.Substring(1, end - 1);
                args = end < command.Length ? command.Substring(end + 1).Trim() : "";
                return;
            }
            var match = Regex.Match(command, @"^(.+?\.exe)(\s+(.*))?$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (match.Success)
            {
                exe = match.Groups[1].Value;
                args = match.Groups[3].Value.Trim();
                return;
            }
            var space = command.IndexOf(' ');
            exe = space < 0 ? command : command.Substring(0, space);
            args = space < 0 ? "" : command.Substring(space + 1).Trim();
        }
    }
}
