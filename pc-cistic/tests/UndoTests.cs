using System;
using System.Collections.Generic;
using Microsoft.Win32;
using KlimaMonsterCistic.Core;
using Xunit;

namespace KlimaMonsterCistic.Tests
{
    [Trait("Potrebuje", "Windows")]
    public sealed class UndoTests : IDisposable
    {
        private const string Box = @"Software\KlimaMonsterCisticTest";
        private const string Full = @"HKEY_CURRENT_USER\" + Box;
        private readonly UndoStore undo = new UndoStore(Full + @"\Undo");

        public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Box, false);

        [Fact]
        public void RestoresOriginalValuesAndRemovesAddedOnes()
        {
            Registry.SetValue(Full, "text", "%TEMP%\\a", RegistryValueKind.ExpandString);
            Registry.SetValue(Full, "data", new byte[] { 2, 0, 0 }, RegistryValueKind.Binary);
            Assert.False(undo.HasChanges);

            undo.SetRegistry(Full, "text", "1", RegistryValueKind.String);
            undo.SetRegistry(Full, "data", new byte[] { 3 }, RegistryValueKind.Binary);
            undo.SetRegistry(Full, "data", new byte[] { 3, 3 }, RegistryValueKind.Binary);
            undo.SetRegistry(Full, "added", 1, RegistryValueKind.DWord);
            undo.SetRegistry(Full + @"\NewKey", "added", 1, RegistryValueKind.DWord);
            Assert.True(undo.HasChanges);
            Assert.Equal(new byte[] { 3, 3 }, (byte[])Registry.GetValue(Full, "data", null));

            var errors = new List<string>();
            Assert.Equal(5, undo.RestoreAll(errors));
            Assert.Empty(errors);
            Assert.False(undo.HasChanges);
            using (var key = Registry.CurrentUser.OpenSubKey(Box))
            {
                Assert.Equal("%TEMP%\\a", key.GetValue("text", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
                Assert.Equal(RegistryValueKind.ExpandString, key.GetValueKind("text"));
                Assert.Equal(new byte[] { 2, 0, 0 }, (byte[])key.GetValue("data"));
                Assert.Null(key.GetValue("added"));
            }
        }
    }
}
