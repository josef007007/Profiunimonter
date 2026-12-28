using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace KlimaMonsterCistic.Core
{
    /// <summary>
    /// Pamatuje si původní hodnoty změněných nastavení, aby šly jedním tlačítkem vrátit.
    /// Leží v HKLM, kam běžný program nesmí zapisovat, takže aplikaci nejde podstrčit cizí hodnoty.
    /// </summary>
    internal sealed class UndoStore
    {
        public const string DefaultLocation = @"HKEY_LOCAL_MACHINE\SOFTWARE\KlimaMonster\CisticPC\Undo";
        private readonly string location;

        public UndoStore(string location = DefaultLocation) { this.location = location; }

        public bool HasChanges
        {
            get { using (var key = Open(location, false)) return key != null && key.SubKeyCount > 0; }
        }

        /// <summary>Uloží dosavadní hodnotu a zapíše novou.</summary>
        public void SetRegistry(string keyPath, string name, object value, RegistryValueKind kind)
        {
            using (var entry = NewEntry("registry"))
            {
                entry.SetValue("Key", keyPath);
                entry.SetValue("Name", name);
                using (var key = Open(keyPath, false))
                {
                    if (key != null && key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
                        entry.SetValue("Old",
                            key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames),
                            key.GetValueKind(name));
                }
            }
            Registry.SetValue(keyPath, name, value, kind);
        }

        public void RecordPowerPlan(string guid) => RecordValue("power", guid);
        public void RecordPua(string value) => RecordValue("pua", value);

        private void RecordValue(string kind, string old)
        {
            using (var entry = NewEntry(kind)) entry.SetValue("Old", old);
        }

        /// <summary>Vrátí vše zpět od nejnovější změny. Co se vrátit nepodaří, zůstane uložené.</summary>
        public int RestoreAll(List<string> errors)
        {
            var restored = 0;
            using (var root = Open(location, true))
            {
                if (root == null) return 0;
                foreach (var id in root.GetSubKeyNames().OrderByDescending(n => n, StringComparer.Ordinal))
                {
                    try
                    {
                        using (var entry = root.OpenSubKey(id)) Restore(entry);
                        root.DeleteSubKey(id);
                        restored++;
                    }
                    catch (Exception e)
                    {
                        errors.Add(e.Message);
                    }
                }
            }
            return restored;
        }

        private static void Restore(RegistryKey entry)
        {
            var old = entry.GetValue("Old", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            ProcResult result;
            switch ((string)entry.GetValue("Kind"))
            {
                case "registry":
                    var name = (string)entry.GetValue("Name");
                    using (var key = Open((string)entry.GetValue("Key"), true))
                    {
                        // Klíč mezitím zmizel (třeba s odinstalovaným programem): není co vracet.
                        if (key == null) return;
                        if (old == null) key.DeleteValue(name, false);
                        else key.SetValue(name, old, entry.GetValueKind("Old"));
                    }
                    return;
                case "power":
                    result = Proc.Run(Proc.System32("powercfg.exe"), "/setactive " + Guid.Parse((string)old),
                        TimeSpan.FromSeconds(30), CancellationToken.None);
                    break;
                case "pua":
                    result = Proc.PowerShell("Set-MpPreference -PUAProtection " + int.Parse((string)old),
                        TimeSpan.FromMinutes(1), CancellationToken.None);
                    break;
                default:
                    return;
            }
            if (!result.Ok) throw new InvalidOperationException("Nastavení se nepodařilo vrátit: " + result.Output.Trim());
        }

        private RegistryKey NewEntry(string kind)
        {
            using (var root = Open(location, true) ?? Create(location))
            {
                var next = root.GetSubKeyNames().Select(n => int.TryParse(n, out var i) ? i : 0)
                    .DefaultIfEmpty(0).Max() + 1;
                var entry = root.CreateSubKey(next.ToString("D6"));
                entry.SetValue("Kind", kind);
                return entry;
            }
        }

        public static RegistryKey Open(string fullPath, bool writable)
        {
            Split(fullPath, out var hive, out var subKey);
            return hive.OpenSubKey(subKey, writable);
        }

        private static RegistryKey Create(string fullPath)
        {
            Split(fullPath, out var hive, out var subKey);
            return hive.CreateSubKey(subKey);
        }

        private static void Split(string fullPath, out RegistryKey hive, out string subKey)
        {
            var slash = fullPath.IndexOf('\\');
            subKey = fullPath.Substring(slash + 1);
            switch (fullPath.Substring(0, slash))
            {
                case "HKEY_LOCAL_MACHINE": hive = Registry.LocalMachine; break;
                case "HKEY_USERS": hive = Registry.Users; break;
                case "HKEY_CURRENT_USER": hive = Registry.CurrentUser; break;
                default: throw new ArgumentException("Neznámá část registru: " + fullPath);
            }
        }
    }
}
