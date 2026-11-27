using QuickProxy.App.Tests.Fakes;
using QuickProxy.App.Properties;
using QuickProxy.App.ViewModels;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.Tests.ViewModels;

public sealed class SettingsViewModelTests
{
    private static readonly AppEntry Existing = new(
        Guid.NewGuid(),
        "Existing",
        "C:\\Apps\\existing.exe",
        "--old",
        null);

    private static readonly string[] Abc = ["A", "B", "C"];
    private static readonly string[] Acb = ["A", "C", "B"];
    private static readonly string[] BCUpdated = ["B", "C-updated"];

    [Fact]
    public async Task ApplicationEditsAndReorderingArePersistedInOrder()
    {
        var store = new RecordingConfigStore { Config = ConfigWith() };
        var saved = new List<AppConfig>();
        var viewModel = Create(store, (config, _) =>
        {
            saved.Add(config);
            return Task.CompletedTask;
        });

        Add(viewModel, "A");
        Add(viewModel, "B");
        Add(viewModel, "C");

        Assert.Equal(Abc, Names(viewModel));

        viewModel.MoveSelectedUp();
        Assert.Equal(Acb, Names(viewModel));

        viewModel.SelectedApplication!.Name = "C-updated";
        viewModel.MoveSelectedDown();

        viewModel.SelectedApplication = viewModel.Applications[0];
        viewModel.DeleteSelected();

        var result = await viewModel.SaveAsync(CancellationToken.None);

        Assert.True(result);
        var persisted = Assert.Single(store.Saves);
        Assert.Equal(BCUpdated, persisted.Applications.Select(app => app.Name));
        Assert.Equal(BCUpdated, saved.Single().Applications.Select(app => app.Name));
        Assert.NotNull(viewModel.SuccessMessage);
        Assert.Null(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task BlankWorkingDirectoryIsPersistedAsNull()
    {
        var store = new RecordingConfigStore();
        var viewModel = Create(store);
        Add(viewModel, "A");
        viewModel.SelectedApplication!.WorkingDirectory = "   ";

        Assert.True(await viewModel.SaveAsync(CancellationToken.None));
        Assert.Null(store.Saves.Single().Applications.Single().WorkingDirectory);
    }

    [Fact]
    public async Task FailedSaveDoesNotReportSuccessOrAdoptNewConfiguration()
    {
        var old = ConfigWith(Existing);
        var store = new RecordingConfigStore
        {
            Config = old,
            SaveException = new ConfigurationException(ConfigurationErrorKind.Unwritable, "disk is read-only"),
        };
        var refreshed = 0;
        var viewModel = Create(store, (_, _) =>
        {
            refreshed++;
            return Task.CompletedTask;
        });

        viewModel.ProxyAddress = "http://127.0.0.1:8090";
        Add(viewModel, "New");
        var result = await viewModel.SaveAsync(CancellationToken.None);

        Assert.False(result);
        Assert.Null(viewModel.SuccessMessage);
        Assert.Contains("disk is read-only", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(old, viewModel.SavedConfig);
        Assert.Equal("http://127.0.0.1:7890", viewModel.SavedConfig.ProxyAddress);
        Assert.Equal(0, refreshed);
        Assert.Empty(store.Saves);
    }

    [Fact]
    public async Task InvalidProxyAddressBlocksSave()
    {
        var store = new RecordingConfigStore();
        var viewModel = Create(store);
        viewModel.ProxyAddress = "http://user:pass@example:8080";

        var result = await viewModel.SaveAsync(CancellationToken.None);

        Assert.False(result);
        Assert.StartsWith(Resources.InvalidProxyAddress.Replace("{0}", string.Empty, StringComparison.Ordinal), viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(store.Saves);
        Assert.Null(viewModel.SuccessMessage);
    }

    [Fact]
    public async Task NonExeApplicationBlocksSave()
    {
        var store = new RecordingConfigStore();
        var viewModel = Create(store);
        Add(viewModel, "Script", "C:\\Apps\\script.ps1");

        var result = await viewModel.SaveAsync(CancellationToken.None);

        Assert.False(result);
        Assert.Contains(".exe", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(store.Saves);
    }

    [Fact]
    public async Task SuccessfulSaveInvokesRefreshHookWithNewEndpoint()
    {
        var store = new RecordingConfigStore();
        var order = new List<string>();
        var viewModel = Create(store, async (config, cancellationToken) =>
        {
            order.Add($"refresh:{config.ProxyAddress}");
            await Task.Yield();
            _ = cancellationToken;
        });

        viewModel.ProxyAddress = "127.0.0.1:8090";
        var result = await viewModel.SaveAsync(CancellationToken.None);

        Assert.True(result);
        Assert.Equal(["refresh:http://127.0.0.1:8090"], order);
        Assert.Equal("http://127.0.0.1:8090", viewModel.SavedConfig.ProxyAddress);
    }

    [Fact]
    public void BrowseUsesFilePickerForSelectedApplication()
    {
        var store = new RecordingConfigStore();
        var picker = new RecordingFilePicker
        {
            ExecutableToReturn = "C:\\Picked\\picked.exe",
            FolderToReturn = "C:\\Picked",
        };
        var viewModel = Create(store, filePicker: picker);
        Add(viewModel, "A");

        viewModel.BrowseExecutable();
        viewModel.BrowseWorkingDirectory();

        Assert.Equal("C:\\Picked\\picked.exe", viewModel.SelectedApplication!.ExecutablePath);
        Assert.Equal("C:\\Picked", viewModel.SelectedApplication!.WorkingDirectory);
    }

    [Fact]
    public void BrowseWithoutSelectionReportsFeedbackInsteadOfSilentlyReturning()
    {
        var store = new RecordingConfigStore();
        var picker = new RecordingFilePicker();
        var viewModel = Create(store, filePicker: picker);

        viewModel.BrowseExecutable();

        Assert.Equal(Resources.SelectApplicationFirstExecutable, viewModel.ErrorMessage);
        Assert.Equal(0, picker.ExecutableCalls);

        viewModel.BrowseWorkingDirectory();

        Assert.Equal(Resources.SelectApplicationFirstDirectory, viewModel.ErrorMessage);
        Assert.Equal(0, picker.FolderCalls);
    }

    [Fact]
    public void AddDeleteAndMoveWithoutSelectionAreSafe()
    {
        var store = new RecordingConfigStore();
        var viewModel = Create(store);

        Assert.False(viewModel.DeleteSelected());
        Assert.False(viewModel.MoveSelectedUp());
        Assert.False(viewModel.MoveSelectedDown());

        viewModel.AddApplication();
        Assert.NotNull(viewModel.SelectedApplication);
    }

    [Fact]
    public async Task SavingAutoStartUsesInjectedServiceNotTheRealStartupFolder()
    {
        var store = new RecordingConfigStore { Config = ConfigWith() };
        var autoStart = new RecordingAutoStartService { Enabled = false };
        var viewModel = Create(store, autoStart: autoStart);

        viewModel.AutoStart = true;
        viewModel.AutoStartDelay = 15;

        Assert.True(await viewModel.SaveAsync(CancellationToken.None));

        Assert.True(autoStart.Enabled);
        Assert.Equal(1, autoStart.EnableCalls);
        Assert.Equal(15, autoStart.LastDelaySeconds);
    }

    [Fact]
    public async Task DisablingAutoStartUsesInjectedService()
    {
        var store = new RecordingConfigStore { Config = ConfigWith() };
        var autoStart = new RecordingAutoStartService { Enabled = true };
        var viewModel = Create(store, autoStart: autoStart);

        viewModel.AutoStart = false;

        Assert.True(await viewModel.SaveAsync(CancellationToken.None));

        Assert.False(autoStart.Enabled);
        Assert.Equal(1, autoStart.DisableCalls);
    }

    [Fact]
    public void AutoStartStateComesFromTheServiceNotFromStaleConfig()
    {
        var store = new RecordingConfigStore
        {
            Config = new AppConfig(1, "http://127.0.0.1:7890", [], autoStart: false),
        };
        var autoStart = new RecordingAutoStartService { Enabled = true };

        var viewModel = Create(store, autoStart: autoStart);

        // The tray toggled auto-start on after the config was loaded.
        Assert.True(viewModel.AutoStart);
    }

    [Fact]
    public async Task AutoStartServiceFailureSurfacesButKeepsSavingConfig()
    {
        var store = new RecordingConfigStore { Config = ConfigWith() };
        var autoStart = new RecordingAutoStartService
        {
            EnableException = new UnauthorizedAccessException("denied"),
        };
        var viewModel = Create(store, autoStart: autoStart);

        viewModel.AutoStart = true;

        var saved = await viewModel.SaveAsync(CancellationToken.None);

        Assert.True(saved);
        Assert.Single(store.Saves);
        Assert.Contains("denied", viewModel.SuccessMessage, StringComparison.Ordinal);
    }

    private static SettingsViewModel Create(
        RecordingConfigStore store,
        Func<AppConfig, CancellationToken, Task>? onSaved = null,
        RecordingFilePicker? filePicker = null,
        RecordingAutoStartService? autoStart = null) =>
        new(
            store.Config,
            store,
            onSaved ?? ((_, _) => Task.CompletedTask),
            new RecordingNotifier(),
            filePicker ?? new RecordingFilePicker(),
            autoStart ?? new RecordingAutoStartService());

    private static void Add(SettingsViewModel viewModel, string name, string? path = null)
    {
        viewModel.AddApplication();
        viewModel.SelectedApplication!.Name = name;
        viewModel.SelectedApplication!.ExecutablePath = path ?? $"C:\\Apps\\{name}.exe";
    }

    private static string[] Names(SettingsViewModel viewModel) =>
        viewModel.Applications.Select(application => application.Name).ToArray();

    private static AppConfig ConfigWith(params AppEntry[] entries) =>
        new(1, "http://127.0.0.1:7890", entries);
}
