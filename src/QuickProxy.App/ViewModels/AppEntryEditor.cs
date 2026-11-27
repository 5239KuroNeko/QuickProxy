using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using QuickProxy.App.Properties;
using QuickProxy.App.Services;
using QuickProxy.Core.Configuration;
using QuickProxy.Core.Contracts;

namespace QuickProxy.App.ViewModels;

/// <summary>
/// A single editable bypass entry. The proxy settings page edits the bypass list
/// as removable chips, so each chip needs its own notification and a stable
/// identifier that survives reordering.
/// </summary>
public sealed class NoProxyEntry : INotifyPropertyChanged
{
    private string _value;

    public NoProxyEntry(string value) => _value = value;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Value
    {
        get => _value;
        set
        {
            if (string.Equals(_value, value, StringComparison.Ordinal))
            {
                return;
            }

            _value = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    }
}

/// <summary>Editable row for the app list. Raw arguments are kept verbatim.</summary>
/// <remarks>
/// The existence check for "verify path" goes through <see cref="IFileSystem"/>
/// so this editor stays free of direct <c>System.IO</c> calls: file access is a
/// platform concern, and tests can substitute a stub that simulates "found" or
/// "path invalid" without touching disk.
/// </remarks>
public sealed class AppEntryEditor : INotifyPropertyChanged
{
    private readonly IFileSystem? _fileSystem;
    private readonly IApplicationIconProvider? _iconProvider;
    private object? _icon;
    private string _name = string.Empty;
    private string _executablePath = string.Empty;
    private string _arguments = string.Empty;
    private string? _workingDirectory;
    private bool _injectProxyServer;

    public AppEntryEditor(
        Guid id,
        IFileSystem? fileSystem = null,
        IApplicationIconProvider? iconProvider = null)
    {
        Id = id;
        _fileSystem = fileSystem;
        _iconProvider = iconProvider;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; }

    public string Name
    {
        get => _name;
        set
        {
            if (SetField(ref _name, value))
            {
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(Initial));
            }
        }
    }

    /// <summary>List label that keeps a brand-new row visibly identifiable.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Resources.UnnamedApplication : Name;

    /// <summary>
    /// The program's own icon, or <see langword="null"/> when the file cannot
    /// supply one. The row shows this in place of its monogram when present.
    /// </summary>
    public object? Icon
    {
        get => _icon;
        private set
        {
            if (!ReferenceEquals(_icon, value))
            {
                _icon = value;
                OnPropertyChanged(nameof(Icon));
                OnPropertyChanged(nameof(HasIcon));
            }
        }
    }

    /// <summary>True when a real program icon is available for this row.</summary>
    public bool HasIcon => Icon is not null;

    /// <summary>
    /// First character of the display name, used as the row's monogram. Falls
    /// back to a bullet so an empty row still renders a stable square instead of
    /// collapsing the avatar column.
    /// </summary>
    public string Initial
    {
        get
        {
            var name = Name.Trim();
            if (name.Length == 0)
            {
                return "\u2022";
            }

            // Culture-aware first text element keeps surrogate pairs and
            // combining marks intact instead of slicing a code unit.
            var enumerator = StringInfo.GetTextElementEnumerator(name);
            return enumerator.MoveNext() ? enumerator.GetTextElement().ToUpperInvariant() : "\u2022";
        }
    }

    public string ExecutablePath
    {
        get => _executablePath;
        set
        {
            if (SetField(ref _executablePath, value))
            {
                OnPropertyChanged(nameof(DisplayExecutablePath));
                OnPropertyChanged(nameof(HasExecutable));
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsConfigured));
                RefreshIcon();
            }
        }
    }

    /// <summary>
    /// Re-reads the icon for the current executable. A provider failure leaves
    /// <see cref="Icon"/> null so the monogram remains the fallback, which keeps
    /// a half-configured or no-longer-present row readable instead of blank.
    /// </summary>
    private void RefreshIcon()
    {
        if (_iconProvider is null || string.IsNullOrWhiteSpace(ExecutablePath))
        {
            Icon = null;
            return;
        }

        try
        {
            Icon = _iconProvider.GetIcon(ExecutablePath.Trim());
        }
        catch (Exception)
        {
            // The contract says providers should not throw, but a broken provider
            // must never take the settings page down over a decorative icon.
            Icon = null;
        }
    }

    /// <summary>List subtitle shown while a new row has no executable yet.</summary>
    public string DisplayExecutablePath =>
        string.IsNullOrWhiteSpace(ExecutablePath) ? Resources.ExecutableNotSelected : ExecutablePath;

    public string Arguments
    {
        get => _arguments;
        set => SetField(ref _arguments, value);
    }

    public string? WorkingDirectory
    {
        get => _workingDirectory;
        set => SetField(ref _workingDirectory, value);
    }

    /// <summary>
    /// When true, launch appends <c>--proxy-server</c> from the current proxy
    /// address; the Arguments text box is left unchanged.
    /// </summary>
    public bool InjectProxyServer
    {
        get => _injectProxyServer;
        set => SetField(ref _injectProxyServer, value);
    }

    /// <summary>Whether this row names a launchable executable at all.</summary>
    public bool HasExecutable => !string.IsNullOrWhiteSpace(ExecutablePath);

    /// <summary>
    /// Whether the row carries everything the launcher needs. The redesigned
    /// list shows this as a readable "configured / needs check" label, never as
    /// colour alone.
    /// </summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Name) &&
        !string.IsNullOrWhiteSpace(ExecutablePath) &&
        ExecutablePath.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    public string StatusText => IsConfigured ? Resources.ApplicationsStatusConfigured : Resources.ApplicationsStatusNeedsCheck;

    /// <summary>
    /// Non-fatal feedback from "verify path". Deliberately excludes a bare
    /// boolean so the view can bind text and tooltip independently; a null value
    /// means nothing has been verified yet.
    /// </summary>
    public string? VerificationMessage
    {
        get => _verificationMessage;
        private set
        {
            if (SetField(ref _verificationMessage, value))
            {
                OnPropertyChanged(nameof(HasVerificationMessage));
            }
        }
    }

    public bool HasVerificationMessage => !string.IsNullOrEmpty(VerificationMessage);

    /// <summary>True when the last verification found the executable missing.</summary>
    public bool IsVerificationWarning
    {
        get => _isVerificationWarning;
        private set => SetField(ref _isVerificationWarning, value);
    }

    /// <summary>Checks the executable on disk without changing any configuration.</summary>
    /// <remarks>
    /// The disk check goes through <see cref="IFileSystem"/>. When no verifier was
    /// injected the method still reports the path as unverified instead of
    /// touching the disk itself: an editor whose only job is presentation should
    /// not silently do I/O.
    /// </remarks>
    public void VerifyExecutable()
    {
        if (!HasExecutable)
        {
            SetVerification(Resources.ApplicationsVerifyMissing, isWarning: true);
            return;
        }

        if (_fileSystem is null || !_fileSystem.FileExists(ExecutablePath.Trim()))
        {
            SetVerification(Resources.ApplicationsVerifyMissing, isWarning: true);
            return;
        }

        SetVerification(Resources.ApplicationsVerifyOk, isWarning: false);
    }

    /// <summary>Clears stale verification feedback after the path changes.</summary>
    public void ClearVerification()
    {
        VerificationMessage = null;
        IsVerificationWarning = false;
    }

    private void SetVerification(string message, bool isWarning)
    {
        IsVerificationWarning = isWarning;
        VerificationMessage = message;
    }

    public AppEntry ToEntry() =>
        new(
            Id,
            Name.Trim(),
            ExecutablePath.Trim(),
            Arguments,
            string.IsNullOrWhiteSpace(WorkingDirectory) ? null : WorkingDirectory.Trim(),
            InjectProxyServer);

    private string? _verificationMessage;
    private bool _isVerificationWarning;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}