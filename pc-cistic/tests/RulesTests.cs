using System;
using System.Xml.Linq;
using KlimaMonsterCistic.Core;
using Xunit;

namespace KlimaMonsterCistic.Tests
{
    public class RulesTests
    {
        [Theory]
        [InlineData("\"C:\\Program Files\\App\\un.exe\" /x 1", "C:\\Program Files\\App\\un.exe", "/x 1")]
        [InlineData("C:\\Program Files\\App\\un.exe /x 1", "C:\\Program Files\\App\\un.exe", "/x 1")]
        [InlineData("C:\\Program Files\\App\\un.exe", "C:\\Program Files\\App\\un.exe", "")]
        [InlineData("\"C:\\App\\un.exe\"", "C:\\App\\un.exe", "")]
        [InlineData("rundll32 a.dll,B", "rundll32", "a.dll,B")]
        public void SplitsCommandLines(string command, string exe, string args)
        {
            CommandLine.Split(command, out var actualExe, out var actualArgs);
            Assert.Equal(exe, actualExe);
            Assert.Equal(args, actualArgs);
        }

        private const string Product = "{12345678-ABCD-1234-ABCD-1234567890AB}";

        [Theory]
        // MSI: /I (změna instalace) se nesmí použít tak, jak je v registru zapsané.
        [InlineData(Product, "MsiExec.exe /I" + Product, null, true, "msiexec.exe", "/x " + Product + " /qn /norestart")]
        [InlineData("App", "MsiExec.exe /X" + Product, null, false, "msiexec.exe", "/x " + Product + " /qn /norestart")]
        [InlineData("App", "\"C:\\A\\un.exe\"", "\"C:\\A\\un.exe\" /quiet", false, "un.exe", "/quiet")]
        [InlineData("App_is1", "\"C:\\A\\unins000.exe\"", null, false, "unins000.exe", "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART")]
        [InlineData("App", "C:\\A B\\nsis.exe", null, false, "nsis.exe", "/S")]
        public void FindsSilentUninstall(string key, string command, string quiet, bool msi, string exe, string args)
        {
            Assert.True(Programs.TrySilentCommand(key, command, quiet, msi, f => f.EndsWith("nsis.exe"),
                out var actualExe, out var actualArgs));
            Assert.EndsWith(exe, actualExe, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(args, actualArgs);
        }

        [Theory]
        [InlineData("C:\\Program Files\\App\\remove-msiexec-helper.exe /q")]
        [InlineData("\"C:\\Program Files\\Google\\Chrome\\Installer\\setup.exe\" --uninstall")]
        public void DoesNotGuessWhenSilentModeIsUnknown(string command) =>
            Assert.False(Programs.TrySilentCommand("App", command, null, false, _ => false, out _, out _));

        [Theory]
        [InlineData("\"C:\\Users\\a\\AppData\\Roaming\\Spotify\\Spotify.exe\" --autostart", true)]
        [InlineData("\"C:\\Program Files (x86)\\Steam\\steam.exe\" -silent", true)]
        [InlineData("\"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe\" --no-startup-window --win-session-start", true)]
        [InlineData("%windir%\\system32\\SecurityHealthSystray.exe", false)]
        [InlineData("\"C:\\Program Files\\Microsoft OneDrive\\OneDrive.exe\" /background", false)]
        [InlineData("\"C:\\Program Files\\Realtek\\Audio\\HDA\\RtkAudUService64.exe\" -background", false)]
        [InlineData("\"C:\\Program Files\\ESET\\ESET Security\\ecmds.exe\" /run", false)]
        [InlineData("\"C:\\Tools\\notsteam.exe\"", false)]
        public void RecommendsOnlyKnownStartupPrograms(string command, bool expected) =>
            Assert.Equal(expected, Startup.IsNotNeeded(command));

        [Fact]
        public void StartupStateMatchesTaskManagerFormat()
        {
            Assert.True(Startup.IsDisabled(Startup.DisabledState(DateTime.UtcNow)));
            Assert.Equal(12, Startup.DisabledState(DateTime.UtcNow).Length);
            Assert.False(Startup.IsDisabled(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
            Assert.False(Startup.IsDisabled(new byte[0]));
        }

        [Theory]
        [InlineData("king.com.CandyCrushSaga", true)]
        [InlineData("Microsoft.WindowsFeedbackHub", true)]
        [InlineData("Microsoft.MicrosoftSolitaireCollection", false)]
        public void OffersKnownStoreApps(string package, bool recommended) =>
            Assert.Equal(recommended, StoreApps.Match(package, package).Recommended);

        [Theory]
        [InlineData("Microsoft.WindowsStore")]
        [InlineData("Microsoft.WindowsCalculator")]
        [InlineData("Microsoft.Windows.Photos")]
        [InlineData("Microsoft.DesktopAppInstaller")]
        [InlineData("Microsoft.SecHealthUI")]
        [InlineData("Microsoft.WindowsNotepad")]
        [InlineData("Microsoft.HEIFImageExtension")]
        public void NeverOffersImportantStoreApps(string package) => Assert.Null(StoreApps.Match(package, package));

        [Theory]
        [InlineData("Scan starting...\r\nScan finished.\r\nScanning C:\\x found no threats.\r\n", false)]
        [InlineData("Scan starting...\r\nScan finished.\r\nScanning C:\\x found 1 threats.\r\n", true)]
        [InlineData("", false)]
        public void ReadsScanVerdict(string output, bool expected) => Assert.Equal(expected, Malware.ReportsThreats(output));

        [Theory]
        [InlineData(2, "CmdTool: Failed with hr = 0x800106ba. Check C:\\x\\MpCmdRun.log for more information", true)]
        [InlineData(2, "CmdTool: Failed with hr = 0x80508018. Check C:\\x\\MpCmdRun.log for more information", false)]
        [InlineData(0, "Scan finished.", false)]
        public void RepeatsScanOnlyWhenServiceWentAway(int code, string output, bool expected) =>
            Assert.Equal(expected, Malware.ServiceWentAway(new ProcResult { ExitCode = code, Output = output }));

        [Fact]
        public void ScheduledTaskIsValidXml()
        {
            var xml = XDocument.Parse(Schedule.Definition("C:\\A & B\\c.exe"));
            Assert.Contains("C:\\A & B\\c.exe", xml.Root.Value);
        }

        [Theory]
        [InlineData(0, "0 B")]
        [InlineData(1536, "2 kB")]
        [InlineData(1610612736, "1,5 GB")]
        [InlineData(25769803776, "24 GB")]
        public void FormatsSizes(long bytes, string expected) => Assert.Equal(expected, Format.Size(bytes));

        [Theory]
        [InlineData(1, "1 soubor")]
        [InlineData(3, "3 soubory")]
        [InlineData(5, "5 souborů")]
        [InlineData(22, "22 souborů")]
        public void UsesCzechPlurals(int n, string expected) =>
            Assert.Equal(expected, Format.Count(n, "soubor", "soubory", "souborů"));
    }
}
