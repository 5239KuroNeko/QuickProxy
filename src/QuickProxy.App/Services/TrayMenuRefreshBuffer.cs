using QuickProxy.App.Models;

namespace QuickProxy.App.Services;

/// <summary>
/// Orders tray-menu model updates against the Windows Forms context-menu
/// lifetime. Rebuilding the drop-down while it is open would close it under the
/// user and dispose the item that is currently dispatching a click, so updates
/// that arrive while the menu is visible are coalesced to the newest model and
/// installed once the menu has actually closed. Keeping the newest model (instead
/// of dropping it) means the next open shows the real proxy state and saved apps
/// even when no further update arrives.
/// </summary>
public sealed class TrayMenuRefreshBuffer
{
    private readonly object _gate = new();
    private readonly Action<TrayMenuViewModel> _apply;
    private readonly Func<bool> _isMenuOpen;
    private TrayMenuViewModel? _pending;

    public TrayMenuRefreshBuffer(Action<TrayMenuViewModel> apply, Func<bool> isMenuOpen)
    {
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(isMenuOpen);

        _apply = apply;
        _isMenuOpen = isMenuOpen;
    }

    internal int PendingCountForTest
    {
        get
        {
            lock (_gate)
            {
                return _pending is null ? 0 : 1;
            }
        }
    }

    public void Publish(TrayMenuViewModel menu)
    {
        ArgumentNullException.ThrowIfNull(menu);

        bool apply;
        lock (_gate)
        {
            _pending = menu;
            apply = !_isMenuOpen();
            if (apply)
            {
                _pending = null;
            }
        }

        if (apply)
        {
            _apply(menu);
        }
    }

    public void MenuClosed()
    {
        // WinForms Closed is authoritative: the drop-down is no longer on screen
        // even if a visibility flag has not propagated yet. Installing the newest
        // buffered model here is what makes the next open show current state.
        TrayMenuViewModel? pending;
        lock (_gate)
        {
            pending = _pending;
            _pending = null;
        }

        if (pending is not null)
        {
            _apply(pending);
        }
    }
}
