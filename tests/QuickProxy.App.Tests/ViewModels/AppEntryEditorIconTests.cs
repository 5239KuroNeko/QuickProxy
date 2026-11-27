using QuickProxy.App.Services;
using QuickProxy.App.ViewModels;

namespace QuickProxy.App.Tests.ViewModels;

/// <summary>
/// Rows show the program's own icon so a list of configured apps is recognisable
/// at a glance. Icon extraction is a platform concern behind
/// <see cref="IApplicationIconProvider"/>: the editor only asks for one and falls
/// back to its monogram when the file cannot supply it, which is the state every
/// new or half-configured row is in.
/// </summary>
public sealed class AppEntryEditorIconTests
{
    [Fact]
    public void NoIconIsRequestedUntilAnExecutableIsSet()
    {
        var provider = new RecordingIconProvider();
        var editor = new AppEntryEditor(Guid.NewGuid(), iconProvider: provider);

        Assert.Null(editor.Icon);

        editor.ExecutablePath = @"C:\Apps\Discord\Discord.exe";

        Assert.Equal(1, provider.Requests);
        Assert.Equal(@"C:\Apps\Discord\Discord.exe", provider.LastPath);
        Assert.NotNull(editor.Icon);
        Assert.True(editor.HasIcon);
    }

    [Fact]
    public void AFailingProviderLeavesTheMonogramAsTheOnlyVisual()
    {
        var editor = new AppEntryEditor(
            Guid.NewGuid(),
            iconProvider: new RecordingIconProvider { ThrowOnRequest = new NotSupportedException("no icon") });

        editor.Name = "Missing";
        editor.ExecutablePath = @"C:\Apps\Missing\Missing.exe";

        // The row must stay usable: no icon, and the monogram still renders.
        Assert.Null(editor.Icon);
        Assert.False(editor.HasIcon);
        Assert.Equal("M", editor.Initial);
    }

    [Fact]
    public void ClearingTheExecutableDropsTheIconAgain()
    {
        var editor = new AppEntryEditor(Guid.NewGuid(), iconProvider: new RecordingIconProvider());
        editor.ExecutablePath = @"C:\Apps\Discord\Discord.exe";
        Assert.True(editor.HasIcon);

        editor.ExecutablePath = string.Empty;

        Assert.Null(editor.Icon);
        Assert.False(editor.HasIcon);
    }

    [Fact]
    public void ChangingTheExecutableRefreshesTheIcon()
    {
        var provider = new RecordingIconProvider();
        var editor = new AppEntryEditor(Guid.NewGuid(), iconProvider: provider);

        editor.ExecutablePath = @"C:\Apps\A\A.exe";
        var first = editor.Icon;
        editor.ExecutablePath = @"C:\Apps\B\B.exe";

        Assert.Equal(2, provider.Requests);
        Assert.Equal(@"C:\Apps\B\B.exe", provider.LastPath);
        Assert.NotSame(first, editor.Icon);
    }

    /// <summary>Returns a stand-in object so the tests can observe replacement.</summary>
    private sealed class RecordingIconProvider : IApplicationIconProvider
    {
        public int Requests { get; private set; }

        public string? LastPath { get; private set; }

        public Exception? ThrowOnRequest { get; set; }

        public object? GetIcon(string executablePath)
        {
            Requests++;
            LastPath = executablePath;
            if (ThrowOnRequest is not null)
            {
                throw ThrowOnRequest;
            }

            return new object();
        }
    }
}
