namespace QuickProxy.Core.Contracts;

public sealed record ProxyPrompt(
    long Revision,
    ProxySnapshot Observed,
    string DesiredServer,
    bool EnableAfterChoice);
