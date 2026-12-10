namespace Zonit.Extensions.Auth;

/// <summary>
/// <see cref="IAuthSessionCache"/> for hosts without a token cache: every call completes
/// immediately. <c>AddAuthExtension()</c> registers it; <c>AddWebsite()</c> replaces it with the
/// HybridCache-backed implementation.
/// </summary>
public sealed class NullAuthSessionCache : IAuthSessionCache
{
    /// <summary>The shared instance.</summary>
    public static NullAuthSessionCache Instance { get; } = new();

    /// <inheritdoc />
    public ValueTask InvalidateTokenAsync(string token, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask InvalidateUserAsync(Guid userId, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;
}
