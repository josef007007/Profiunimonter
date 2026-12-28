using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using KlimaMonsterCistic.Core;
using Xunit;

namespace KlimaMonsterCistic.Tests
{
    /// <summary>Mazání na skutečném disku Windows. Každý test má vlastní složku.</summary>
    [Trait("Potrebuje", "Windows")]
    public sealed class FileTests : IDisposable
    {
        private readonly string box;
        private readonly string root;
        private readonly DateTime yesterday = DateTime.UtcNow.AddDays(-1);

        public FileTests()
        {
            box = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "cistic-test-" + Guid.NewGuid().ToString("N"));
            root = Path.Combine(box, "temp");
            Directory.CreateDirectory(root);
        }

        public void Dispose() => Process.Start(new ProcessStartInfo("cmd.exe", "/c rd /s /q \"\\\\?\\" + box + "\"")
            { UseShellExecute = false }).WaitForExit();

        private string Write(string path, bool old = true)
        {
            path = path.StartsWith(@"\\?\") ? path : Path.Combine(box, path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "0123456789");
            if (old) Age(path);
            return path;
        }

        private static void Age(string path)
        {
            var date = DateTime.UtcNow.AddDays(-40);
            for (; Path.GetFileName(path).Length > 0 && !Path.GetFileName(path).StartsWith("cistic-test"); path = Path.GetDirectoryName(path))
            {
                if (File.Exists(path)) { File.SetCreationTimeUtc(path, date); File.SetLastWriteTimeUtc(path, date); }
                else { Directory.SetCreationTimeUtc(path, date); Directory.SetLastWriteTimeUtc(path, date); }
            }
        }

        private static void Junction(string link, string target)
        {
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
                { UseShellExecute = false }))
            {
                p.WaitForExit();
                Assert.Equal(0, p.ExitCode);
            }
        }

        private CleanStats Clean(bool dryRun = false, bool wholeFolders = true)
        {
            var stats = new CleanStats();
            SafeDelete.CleanContents(root, yesterday, wholeFolders, dryRun, stats, CancellationToken.None);
            return stats;
        }

        [Fact]
        public void DeletesOldAndKeepsNew()
        {
            var old = Write(@"temp\old.tmp");
            var oldNested = Write(@"temp\a\b\old.tmp");
            var fresh = Write(@"temp\fresh.tmp", false);
            var stats = Clean();
            Assert.False(File.Exists(old));
            Assert.False(Directory.Exists(Path.Combine(root, "a")));
            Assert.True(File.Exists(fresh));
            Assert.Equal(2, stats.Files);
            Assert.Equal(20, stats.Bytes);
            Assert.True(Directory.Exists(root));
            Assert.False(File.Exists(oldNested));
        }

        [Fact]
        public void PreviewCountsButDeletesNothing()
        {
            var old = Write(@"temp\a\old.tmp");
            Assert.Equal(1, Clean(dryRun: true).Files);
            Assert.True(File.Exists(old));
        }

        [Fact]
        public void NeverFollowsJunctionToDocuments()
        {
            var document = Write(@"Dokumenty\rodina\foto.jpg");
            Write(@"temp\sub\old.tmp");
            Junction(Path.Combine(root, "odkaz"), Path.Combine(box, "Dokumenty"));
            Junction(Path.Combine(root, "sub", "odkaz"), Path.Combine(box, "Dokumenty"));
            Clean(wholeFolders: false);
            Clean(wholeFolders: true);
            Assert.True(File.Exists(document));
        }

        [Fact]
        public void RefusesRootReplacedByJunction()
        {
            var document = Write(@"Dokumenty\foto.jpg");
            Directory.Delete(root);
            Junction(root, Path.Combine(box, "Dokumenty"));
            Clean(wholeFolders: false);
            Assert.True(File.Exists(document));
        }

        [Fact]
        public void RefusesPathLeadingThroughJunction()
        {
            var document = Write(@"Dokumenty\WER\foto.jpg");
            Junction(Path.Combine(box, "Local"), Path.Combine(box, "Dokumenty"));
            var stats = new CleanStats();
            SafeDelete.CleanContents(Path.Combine(box, @"Local\WER"), yesterday, false, false, stats, CancellationToken.None);
            Assert.True(File.Exists(document));
            Assert.Equal(1, stats.Skipped);
        }

        [Fact]
        public void KeepsWholeFolderWhenAnythingInsideIsOpen()
        {
            var open = Write(@"temp\app\nested\open.dat");
            var sibling = Write(@"temp\app\sibling.dat");
            using (File.Open(open, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) Clean();
            Assert.True(File.Exists(sibling));
            Assert.True(File.Exists(open));
        }

        [Fact]
        public void KeepsWholeFolderWhenAnythingInsideIsNew()
        {
            var old = Write(@"temp\app\old.dat");
            Write(@"temp\app\nested\new.dat", false);
            Directory.SetLastWriteTimeUtc(Path.Combine(root, "app"), DateTime.UtcNow.AddDays(-40));
            Clean();
            Assert.True(File.Exists(old));
        }

        [Fact]
        public void DeletesReadOnlyAndVeryLongPaths()
        {
            var readOnly = Write(@"temp\ro.tmp");
            File.SetAttributes(readOnly, FileAttributes.ReadOnly);
            var deep = @"\\?\" + Path.Combine(root, string.Join(@"\", Enumerable.Repeat(new string('x', 60), 6)), "old.tmp");
            Write(deep);
            Clean();
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }

        [Fact]
        public void RecycleBinLosesOnlyItemsDeletedLongAgo()
        {
            void Delete(string id, int daysAgo, bool folder)
            {
                if (folder) Write(@"temp\$R" + id + @"\uvnitr.txt", false);
                else Write(@"temp\$R" + id, false);
                using (var record = new BinaryWriter(File.Create(Path.Combine(root, "$I" + id))))
                {
                    record.Write(2L);
                    record.Write(10L);
                    record.Write(DateTime.UtcNow.AddDays(-daysAgo).ToFileTimeUtc());
                }
            }
            Delete("OLD.txt", 31, false);
            Delete("OLDDIR", 45, true);
            Delete("NEW.txt", 29, false);
            File.WriteAllText(Path.Combine(root, "$IBROKEN"), "x");
            var stats = new CleanStats();
            Cleanup.CleanBin(root, DateTime.UtcNow - Cleanup.RecycleAge, false, stats, CancellationToken.None);
            Assert.Equal(new[] { "$IBROKEN", "$INEW.txt", "$RNEW.txt" },
                Directory.GetFileSystemEntries(root).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
            Assert.Equal(2, stats.Files);
        }

        [Fact]
        public void BrowserCachesDoNotIncludeUserData()
        {
            foreach (var file in new[]
            {
                @"temp\Default\Cache\Cache_Data\f_1", @"temp\Default\Code Cache\js\1", @"temp\Profile 2\GPUCache\1",
                @"temp\Default\Login Data", @"temp\Default\History", @"temp\Default\Network\Cookies", @"temp\System Profile\Cache\1",
            }) Write(file);
            var folders = Cleanup.CacheFolders(root, false).Select(f => f.Substring(root.Length + 1)).OrderBy(f => f, StringComparer.Ordinal);
            Assert.Equal(new[] { @"Default\Cache", @"Default\Code Cache", @"Profile 2\GPUCache" }, folders);
        }
    }
}
