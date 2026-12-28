using System;
using System.Collections.Generic;
using System.Threading;

namespace KlimaMonsterCistic.Core
{
    internal enum StepState { Waiting, Running, Done, Warning, Failed, Skipped }

    internal sealed class StepResult
    {
        public StepState State = StepState.Done;
        public string Summary = "";
        public readonly List<string> Details = new List<string>();
        public long FreedBytes;
        public int Threats;
        public int Removed;
        public bool RestartNeeded;

        public static StepResult Skip(string why) => new StepResult { State = StepState.Skipped, Summary = why };
        public static StepResult Warn(string what) => new StepResult { State = StepState.Warning, Summary = what };
        public static StepResult Ok(string what) => new StepResult { Summary = what };
    }

    internal sealed class StepContext
    {
        public CancellationToken Cancel;
        public TargetUser User;
        public UndoStore Undo;
        /// <summary>Krátký popis toho, co se právě děje.</summary>
        public Action<string> Status = _ => { };
    }

    internal sealed class Step
    {
        public readonly string Title;
        public readonly Func<StepContext, StepResult> Run;
        public StepState State = StepState.Waiting;
        public StepResult Result;

        public Step(string title, Func<StepContext, StepResult> run)
        {
            Title = title;
            Run = run;
        }
    }

    internal static class Format
    {
        private static readonly System.Globalization.CultureInfo Czech =
            System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");

        public static string Size(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            string[] units = { "kB", "MB", "GB", "TB" };
            double value = bytes;
            var unit = -1;
            do { value /= 1024; unit++; } while (value >= 1024 && unit < units.Length - 1);
            return value.ToString(value < 10 && unit > 0 ? "0.0" : "0", Czech) + " " + units[unit];
        }

        /// <summary>Česká množná čísla: 1 soubor, 2 soubory, 5 souborů.</summary>
        public static string Count(int n, string one, string few, string many) =>
            n.ToString("N0", Czech) + " " + (n == 1 ? one : n >= 2 && n <= 4 ? few : many);
    }
}
