using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

/// <summary>
/// Guards the file-existence contract of <see cref="AppEntryEditor.VerifyExecutable"/>.
/// </summary>
/// <remarks>
/// The editor must answer "does this executable exist" without performing I/O
/// itself: the check goes through <see cref="IFileSystem"/>, so tests can
/// simulate a found or missing file without touching disk.
/// </remarks>
public sealed class AppEntryEditorVerifyTests
{
    [Fact]
    public void VerifyExecutableReportsOkWhenFileExists()
    {
        var fs = new StubFileSystem();
        fs.AddExisting(@"C:\Apps\alpha.exe");
        var editor = new AppEntryEditor(Guid.NewGuid(), fs)
        {
            Name = "Alpha",
            ExecutablePath = @"C:\Apps\alpha.exe",
        };

        editor.VerifyExecutable();

        Assert.False(editor.IsVerificationWarning);
        Assert.False(string.IsNullOrWhiteSpace(editor.VerificationMessage));
    }

    [Fact]
    public void VerifyExecutableReportsMissingWhenFileDoesNotExist()
    {
        var editor = new AppEntryEditor(Guid.NewGuid(), new StubFileSystem())
        {
            Name = "Beta",
            ExecutablePath = @"C:\Apps\missing.exe",
        };

        editor.VerifyExecutable();

        Assert.True(editor.IsVerificationWarning);
    }

    [Fact]
    public void VerifyExecutableReportsMissingWhenNoFileSystemInjected()
    {
        // Without a filesystem the editor must not silently touch disk; it
        // reports the path as unverified instead.
        var editor = new AppEntryEditor(Guid.NewGuid())
        {
            Name = "Gamma",
            ExecutablePath = @"C:\Apps\gamma.exe",
        };

        editor.VerifyExecutable();

        Assert.True(editor.IsVerificationWarning);
    }

    [Fact]
    public void VerifyExecutableReportsMissingWhenNoExecutableAtAll()
    {
        var editor = new AppEntryEditor(Guid.NewGuid(), new StubFileSystem()) { Name = "Delta" };

        editor.VerifyExecutable();

        Assert.True(editor.IsVerificationWarning);
    }

    [Fact]
    public void ClearVerificationResetsMessageAndWarning()
    {
        var editor = new AppEntryEditor(Guid.NewGuid(), new StubFileSystem())
        {
            Name = "Epsilon",
            ExecutablePath = @"C:\Apps\missing.exe",
        };
        editor.VerifyExecutable();
        Assert.True(editor.HasVerificationMessage);

        editor.ClearVerification();

        Assert.Null(editor.VerificationMessage);
        Assert.False(editor.IsVerificationWarning);
    }
}
