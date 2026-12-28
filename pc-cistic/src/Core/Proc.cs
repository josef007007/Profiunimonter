using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace KlimaMonsterCistic.Core
{
    internal sealed class ProcResult
    {
        public int ExitCode;
        public string Output = "";
        public bool TimedOut;
        public bool Ok => !TimedOut && ExitCode == 0;
    }

    internal static class Proc
    {
        /// <summary>Úplná cesta k nástroji Windows, aby se nespustil stejně pojmenovaný soubor odjinud.</summary>
        public static string System32(string file) => Path.Combine(Environment.SystemDirectory, file);

        /// <summary>Spustí nástroj na pozadí a přečte jeho výstup. Při zrušení nebo vypršení času ho ukončí.</summary>
        public static ProcResult Run(string exe, string args, TimeSpan timeout, CancellationToken cancel,
            Encoding encoding = null)
        {
            var output = new StringBuilder();
            var info = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = encoding,
                StandardErrorEncoding = encoding,
                WorkingDirectory = Environment.SystemDirectory,
            };
            using (var process = new Process { StartInfo = info })
            {
                DataReceivedEventHandler append = (s, e) =>
                {
                    if (e.Data == null) return;
                    lock (output) output.AppendLine(e.Data);
                };
                process.OutputDataReceived += append;
                process.ErrorDataReceived += append;
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                var finished = Wait(process, timeout, cancel);
                if (!finished)
                {
                    Kill(process);
                    cancel.ThrowIfCancellationRequested();
                    return new ProcResult { ExitCode = -1, TimedOut = true, Output = output.ToString() };
                }
                process.WaitForExit(); // dočte zbytek výstupu
                lock (output) return new ProcResult { ExitCode = process.ExitCode, Output = output.ToString() };
            }
        }

        /// <summary>
        /// Spustí odinstalátor. Nikdy ho neukončuje násilím: program odinstalovaný napůl
        /// je horší než program, který v počítači zůstal.
        /// </summary>
        public static ProcResult RunInstaller(string exe, string args, TimeSpan timeout)
        {
            var info = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
            };
            using (var process = Process.Start(info))
            {
                return process.WaitForExit((int)timeout.TotalMilliseconds)
                    ? new ProcResult { ExitCode = process.ExitCode }
                    : new ProcResult { ExitCode = -1, TimedOut = true };
            }
        }

        /// <param name="script">Nesmí obsahovat dvojité uvozovky.</param>
        public static ProcResult PowerShell(string script, TimeSpan timeout, CancellationToken cancel)
        {
            if (script.IndexOf('"') >= 0) throw new ArgumentException("Skript nesmí obsahovat uvozovky.", nameof(script));
            return Run(System32(@"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
                "$ErrorActionPreference='Stop'; " + script + "\"",
                timeout, cancel, new UTF8Encoding(false));
        }

        private static bool Wait(Process process, TimeSpan timeout, CancellationToken cancel)
        {
            var watch = Stopwatch.StartNew();
            while (!process.WaitForExit(250))
            {
                if (cancel.IsCancellationRequested || watch.Elapsed > timeout) return false;
            }
            return true;
        }

        private static void Kill(Process process)
        {
            try { process.Kill(); }
            catch (InvalidOperationException) { /* mezitím skončil sám */ }
            catch (System.ComponentModel.Win32Exception) { /* chráněný proces */ }
        }
    }
}
