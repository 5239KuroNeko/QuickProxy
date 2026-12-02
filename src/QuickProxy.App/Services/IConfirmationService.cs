namespace QuickProxy.App.Services;

/// <summary>
/// Asks the user to confirm a decision that discards work or removes something.
/// </summary>
/// <remarks>
/// This exists so the settings window can request confirmation without owning a
/// dialog: a test can substitute a stub, and the real implementation differs
/// only in how it renders. It never performs the action itself.
/// </remarks>
public interface IConfirmationService
{
    /// <summary>
    /// Shows a confirmation with an affirmative action and an explicit
    /// alternative (for example save vs discard). There is no cancel control on
    /// the real dialog; <see cref="ConfirmationOutcome.Cancel"/> is reserved for
    /// test stubs that need a "stay put" path.
    /// </summary>
    ConfirmationOutcome Confirm(
        string heading,
        string body,
        string primaryText,
        string secondaryText);
}

/// <summary>Which button dismissed a confirmation.</summary>
public enum ConfirmationOutcome
{
    /// <summary>The affirmative action.</summary>
    Primary,

    /// <summary>The explicit alternative (for example "discard changes").</summary>
    Secondary,

    /// <summary>Stay put. Used by test stubs; the real dialog has no cancel control.</summary>
    Cancel,
}