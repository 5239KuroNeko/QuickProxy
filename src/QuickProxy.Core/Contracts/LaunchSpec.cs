namespace QuickProxy.Core.Contracts;

/// <summary>
/// Fully resolved process launch specification. Environment overrides are applied
/// on top of the inherited parent environment.
/// </summary>
public sealed record LaunchSpec(
    string FileName,
    string Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string> EnvironmentOverrides);
