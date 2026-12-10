using Microsoft.Extensions.Logging;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Log events of the session token cache and the circuit authentication refresh. Source-generated;
/// the event ids are stable (11xx), and no message ever carries a session token or its hash.
/// </summary>
internal static partial class SessionAuthenticationLog
{
    [LoggerMessage(
        EventId = 1101,
        Level = LogLevel.Error,
        Message = "Rejected the {Section} options: {Failures} At startup the host stops; on a reload the previous values stay in force.")]
    public static partial void SessionOptionsRejected(ILogger logger, string section, string failures);

    [LoggerMessage(
        EventId = 1111,
        Level = LogLevel.Debug,
        Message = "Invalidated one session token in the session cache.")]
    public static partial void SessionTokenInvalidated(ILogger logger);

    [LoggerMessage(
        EventId = 1112,
        Level = LogLevel.Debug,
        Message = "Invalidated every cached session of user {UserId}.")]
    public static partial void SessionUserInvalidated(ILogger logger, Guid userId);

    /// <remarks>
    /// <c>Warning</c> without the exception: the framework logs the exception itself (it leaves the
    /// pipeline unhandled, by design). This entry says what it means for the user.
    /// </remarks>
    [LoggerMessage(
        EventId = 1121,
        Level = LogLevel.Warning,
        Message = "A circuit's authentication refresh failed: IAuthSource threw {ExceptionType}. Nobody is signed out; the connection is not extended, closes when its authentication expires and reconnects.")]
    public static partial void CircuitRefreshFailed(ILogger logger, string exceptionType);

    [LoggerMessage(
        EventId = 1131,
        Level = LogLevel.Debug,
        Message = "Updated the circuit's identity of user {UserId}: name, roles or permissions changed.")]
    public static partial void CircuitIdentityUpdated(ILogger logger, Guid userId);

    [LoggerMessage(
        EventId = 1132,
        Level = LogLevel.Information,
        Message = "Signed user {UserId} out of a circuit: its connection was re-authenticated and the session no longer resolves.")]
    public static partial void CircuitSignedOutSessionGone(ILogger logger, Guid userId);

    [LoggerMessage(
        EventId = 1133,
        Level = LogLevel.Information,
        Message = "Signed user {UserId} out of a circuit: its connection was re-authenticated as user {OtherUserId}, and a circuit is never switched to another user.")]
    public static partial void CircuitSignedOutUserChanged(ILogger logger, Guid userId, Guid otherUserId);

    [LoggerMessage(
        EventId = 1134,
        Level = LogLevel.Debug,
        Message = "Left the circuit's identity alone: {Reason}.")]
    public static partial void CircuitIdentityLeftAlone(ILogger logger, string reason);

    [LoggerMessage(
        EventId = 1136,
        Level = LogLevel.Information,
        Message = "Signed user {UserId} out of a circuit: its session was invalidated and no longer resolves.")]
    public static partial void CircuitSignedOutSessionInvalidated(ILogger logger, Guid userId);

    /// <remarks>With the exception: nothing else logs it — the lookup ran outside any request.</remarks>
    [LoggerMessage(
        EventId = 1137,
        Level = LogLevel.Warning,
        Message = "Re-checking {CircuitCount} circuit(s) after a session invalidation failed: IAuthSource threw. Nobody is signed out; the circuits keep their identity until their next authentication refresh.")]
    public static partial void CircuitRecheckFailed(ILogger logger, int circuitCount, Exception exception);

    [LoggerMessage(
        EventId = 1135,
        Level = LogLevel.Debug,
        Message = "Ignored an authentication state the host handed the circuit: it failed.")]
    public static partial void HostStateFailed(ILogger logger, Exception exception);
}
