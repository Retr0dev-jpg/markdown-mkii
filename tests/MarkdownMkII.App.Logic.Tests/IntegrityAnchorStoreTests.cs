using MarkdownMkII.Services.Interop;
using Microsoft.Win32;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class IntegrityAnchorStoreTests
{
    [Fact]
    public void AnchorRoundTripsProtectedAndCanBeForgotten()
    {
        if (!OperatingSystem.IsWindows()) return;
        var store = new IntegrityAnchorStore();
        var archive = "test-" + Guid.NewGuid().ToString("N");
        var value = Enumerable.Range(0, 72).Select(i => (byte)i).ToArray();
        try
        {
            Assert.Null(store.Load(archive));
            store.Store(archive, value);
            Assert.Equal(value, store.Load(archive));
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Markdown MkII\Integrity"))
                Assert.NotEqual(value, (byte[])key!.GetValue(archive)!);
        }
        finally { store.Forget(archive); }
        Assert.Null(store.Load(archive));
    }

    [Fact]
    public void AnchorThatCannotBeDecryptedLoadsAsMissing()
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = TestKeyPath();
        try
        {
            var store = new IntegrityAnchorStore(path);
            using (var key = Registry.CurrentUser.CreateSubKey(path, writable: true))
                key.SetValue("foreign", Enumerable.Range(0, 64).Select(i => (byte)(i * 7)).ToArray(), RegistryValueKind.Binary);
            Assert.Null(store.Load("foreign"));
        }
        finally { IntegrityAnchorStore.ForgetAll(path); }
    }

    [Fact]
    public void ForgetAllRemovesTheAnchorsOfEveryArchive()
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = TestKeyPath();
        try
        {
            var store = new IntegrityAnchorStore(path);
            store.Store("first", [1, 2, 3]);
            store.Store("second", [4, 5, 6]);
            IntegrityAnchorStore.ForgetAll(path);
            Assert.Null(store.Load("first"));
            Assert.Null(store.Load("second"));
            using var key = Registry.CurrentUser.OpenSubKey(path);
            Assert.Null(key);
            IntegrityAnchorStore.ForgetAll(path);
        }
        finally { IntegrityAnchorStore.ForgetAll(path); }
    }

    // One level under Software, so ForgetAll leaves nothing behind.
    private static string TestKeyPath() => @"Software\MarkdownMkII.Tests." + Guid.NewGuid().ToString("N");
}
