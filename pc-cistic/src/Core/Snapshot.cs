using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KlimaMonsterCistic.Core
{
    /// <summary>Stav počítače zjištěný před spuštěním. Nic nemění.</summary>
    internal sealed class Snapshot
    {
        public TargetUser User;
        public long TempBytes, BrowserBytes, ErrorReportBytes, RecycleBytes, UpdateBytes;
        public List<string> RunningBrowsers = new List<string>();
        public List<InstalledProgram> Programs = new List<InstalledProgram>();
        public List<StoreApp> StoreApps = new List<StoreApp>();
        public List<StartupItem> Startup = new List<StartupItem>();
        public bool DefenderRuns, HasBattery, WeeklyMaintenance;
        public List<string> OtherAntiviruses = new List<string>();
        public string Drive;
        public long DriveFree, DriveTotal;

        public static Snapshot Load(CancellationToken cancel)
        {
            var s = new Snapshot { User = TargetUser.Detect() };
            Parallel.Invoke(new ParallelOptions { CancellationToken = cancel },
                () => s.TempBytes = Cleanup.Temp(s.User, true, cancel).Bytes,
                () => s.BrowserBytes = Cleanup.BrowserCaches(s.User, true, s.RunningBrowsers, cancel).Bytes,
                () => s.ErrorReportBytes = Cleanup.ErrorReports(s.User, true, cancel).Bytes,
                () => s.RecycleBytes = Cleanup.RecycleBin(s.User, true, cancel).Bytes,
                () => s.UpdateBytes = Cleanup.UpdateCacheSize(cancel).Bytes,
                () => s.Programs = Core.Programs.Load(s.User),
                () => s.StoreApps = Core.StoreApps.Load(s.User, cancel),
                () => s.Startup = Core.Startup.Load(s.User),
                () =>
                {
                    s.OtherAntiviruses = Malware.OtherAntiviruses();
                    s.DefenderRuns = Malware.WaitForDefender(TimeSpan.FromSeconds(s.OtherAntiviruses.Count > 0 ? 0 : 15), cancel);
                },
                () => s.WeeklyMaintenance = Schedule.Exists);

            var battery = SystemInformation.PowerStatus.BatteryChargeStatus;
            s.HasBattery = battery != BatteryChargeStatus.Unknown && (battery & BatteryChargeStatus.NoSystemBattery) == 0;
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
            s.Drive = drive.Name.TrimEnd('\\');
            s.DriveFree = drive.AvailableFreeSpace;
            s.DriveTotal = drive.TotalSize;
            return s;
        }
    }
}
