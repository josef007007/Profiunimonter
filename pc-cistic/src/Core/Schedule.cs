using System;
using System.IO;
using System.Reflection;
using System.Security;
using System.Text;
using System.Threading;

namespace KlimaMonsterCistic.Core
{
    /// <summary>
    /// Pravidelná týdenní údržba. Úloha běží s vysokými právy, proto se spouští kopie v Program Files,
    /// kterou běžný program nemůže přepsat.
    /// </summary>
    internal static class Schedule
    {
        private const string TaskName = @"\KlimaMonster\Cistic PC";

        public static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KlimaMonster", "CisticPC");
        private static string InstalledExe => Path.Combine(Folder, "KlimaMonsterCistic.exe");

        public static bool Exists =>
            Proc.Run(Proc.System32("schtasks.exe"), "/Query /TN \"" + TaskName + "\"",
                TimeSpan.FromSeconds(30), CancellationToken.None).Ok;

        public static StepResult Set(StepContext context, bool enabled)
        {
            var schtasks = Proc.System32("schtasks.exe");
            var timeout = TimeSpan.FromMinutes(1);
            if (!enabled)
                return Proc.Run(schtasks, "/Delete /F /TN \"" + TaskName + "\"", timeout, context.Cancel).Ok
                    ? StepResult.Ok("Pravidelná údržba je vypnutá.")
                    : StepResult.Warn("Pravidelnou údržbu se nepodařilo vypnout.");

            Directory.CreateDirectory(Folder);
            var self = Assembly.GetExecutingAssembly().Location;
            if (!string.Equals(self, InstalledExe, StringComparison.OrdinalIgnoreCase)) File.Copy(self, InstalledExe, true);

            var definition = Path.Combine(Folder, "uloha.xml");
            File.WriteAllText(definition, Definition(InstalledExe), Encoding.Unicode);
            try
            {
                var run = Proc.Run(schtasks, "/Create /F /TN \"" + TaskName + "\" /XML \"" + definition + "\"", timeout, context.Cancel);
                return run.Ok
                    ? StepResult.Ok("Údržba poběží každou neděli v poledne, nebo při nejbližším dalším zapnutí.")
                    : StepResult.Warn("Úlohu se nepodařilo naplánovat: " + run.Output.Trim());
            }
            finally { File.Delete(definition); }
        }

        internal static string Definition(string exe) => @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>Týdenní čištění a kontrola malwaru (KlimaMonster Čistič PC)</Description></RegistrationInfo>
  <Triggers><CalendarTrigger>
    <StartBoundary>2025-01-05T12:00:00</StartBoundary>
    <ScheduleByWeek><WeeksInterval>1</WeeksInterval><DaysOfWeek><Sunday /></DaysOfWeek></ScheduleByWeek>
  </CalendarTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <ExecutionTimeLimit>PT6H</ExecutionTimeLimit>
    <Priority>8</Priority>
  </Settings>
  <Actions Context=""Author""><Exec>
    <Command>" + SecurityElement.Escape(exe) + @"</Command><Arguments>/auto</Arguments>
  </Exec></Actions>
</Task>";
    }
}
