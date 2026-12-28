using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace KlimaMonsterCistic.Core
{
    internal sealed class StoreApp
    {
        public string Name;
        public string PackageName;
        public string FullName;
        public bool Recommended;
    }

    /// <summary>Předinstalované aplikace z Microsoft Store. Nabízí se jen níže uvedené, nic jiného.</summary>
    internal static class StoreApps
    {
        private sealed class Known
        {
            public readonly string Pattern, Name;
            public readonly bool Recommended;
            public Known(string pattern, string name, bool recommended)
            {
                Pattern = pattern; Name = name; Recommended = recommended;
            }
        }

        // Předvybrané jsou reklamní hry a nástroje, které už Microsoft ukončil nebo jen propagují jeho služby.
        // Co někdo může běžně používat, je v nabídce nezaškrtnuté.
        private static readonly Known[] Catalogue =
        {
            new Known(@"^king\.com\.", "Reklamní hra (Candy Crush a podobné)", true),
            new Known(@"\.(MarchofEmpires|HiddenCity|DisneyMagicKingdoms|Asphalt8Airborne|FarmHeroesSaga|BubbleWitch3Saga)$", "Reklamní hra", true),
            new Known(@"^Microsoft\.549981C3F5F10$", "Cortana", true),
            new Known(@"^Microsoft\.Getstarted$", "Tipy k Windows", true),
            new Known(@"^Microsoft\.WindowsFeedbackHub$", "Centrum Feedback", true),
            new Known(@"^Microsoft\.MixedReality\.Portal$", "Portál hybridní reality", true),
            new Known(@"^Microsoft\.OneConnect$", "Mobilní tarify", true),
            new Known(@"^Microsoft\.Wallet$", "Microsoft Wallet", true),
            new Known(@"^Microsoft\.MicrosoftOfficeHub$", "Microsoft 365 (propagační rozcestník)", false),
            new Known(@"^Microsoft\.BingNews$", "Zprávy", false),
            new Known(@"^Microsoft\.MicrosoftSolitaireCollection$", "Solitaire (karetní hry)", false),
            new Known(@"^Microsoft\.Microsoft3DViewer$", "3D prohlížeč", false),
            new Known(@"^Microsoft\.Print3D$", "Print 3D", false),
            new Known(@"^Microsoft\.WindowsMaps$", "Mapy", false),
            new Known(@"^Microsoft\.ZuneVideo$", "Filmy a TV", false),
            new Known(@"^Microsoft\.SkypeApp$", "Skype", false),
            new Known(@"^Microsoft\.People$", "Lidé", false),
            new Known(@"^Microsoft\.PowerAutomateDesktop$", "Power Automate", false),
            new Known(@"^Clipchamp\.Clipchamp$", "Clipchamp (střih videa)", false),
            new Known(@"\.LinkedInforWindows$", "LinkedIn", false),
            new Known(@"\.TikTok$", "TikTok", false),
            new Known(@"\.PrimeVideo$", "Prime Video", false),
            new Known(@"^Disney\.", "Disney+", false),
        };

        internal static StoreApp Match(string packageName, string fullName)
        {
            var known = Catalogue.FirstOrDefault(k => Regex.IsMatch(packageName, k.Pattern, RegexOptions.IgnoreCase));
            return known == null ? null : new StoreApp
            {
                Name = known.Name, PackageName = packageName, FullName = fullName, Recommended = known.Recommended,
            };
        }

        public static List<StoreApp> Load(TargetUser user, CancellationToken cancel)
        {
            var apps = new List<StoreApp>();
            if (user == null) return apps;
            var result = Proc.PowerShell("Get-AppxPackage -User '" + user.Sid + "' | " +
                "Where-Object { -not $_.IsFramework -and -not $_.NonRemovable } | " +
                "ForEach-Object { $_.Name + '|' + $_.PackageFullName }", TimeSpan.FromMinutes(2), cancel);
            if (!result.Ok) return apps;
            foreach (var line in result.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('|');
                if (parts.Length != 2) continue;
                var app = Match(parts[0], parts[1].Trim());
                if (app != null) apps.Add(app);
            }
            return apps.OrderByDescending(a => a.Recommended)
                .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static StepResult Remove(StepContext context, IReadOnlyCollection<StoreApp> apps)
        {
            var result = new StepResult();
            foreach (var app in apps)
            {
                context.Cancel.ThrowIfCancellationRequested();
                context.Status("Odebírám " + app.Name);
                if (!Regex.IsMatch(app.FullName, @"^[A-Za-z0-9._~-]+$")) continue;
                var run = Proc.PowerShell("Remove-AppxPackage -Package '" + app.FullName + "' -User '" +
                    context.User.Sid + "'", TimeSpan.FromMinutes(5), context.Cancel);
                if (run.Ok) result.Removed++;
                result.Details.Add((run.Ok ? "Odebráno: " : "Neodebráno: ") + app.Name + " (" + app.PackageName + ")");
            }
            // Bez tohoto by Windows reklamní aplikace časem samy nainstalovaly znovu.
            context.Undo.SetRegistry(context.User.RegistryPath(
                @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"),
                "SilentInstalledAppsEnabled", 0, RegistryValueKind.DWord);
            result.Summary = "Odebráno " + result.Removed + " z " + apps.Count + ".";
            if (result.Removed < apps.Count) result.State = StepState.Warning;
            return result;
        }
    }
}
