using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Zonit.Extensions.Website;

/// <summary>
/// Validates <see cref="SessionAuthenticationOptions"/> from its data annotations — generated at
/// build time, no reflection.
/// </summary>
[OptionsValidator]
internal sealed partial class SessionAuthenticationOptionsValidator : IValidateOptions<SessionAuthenticationOptions>;

/// <summary>
/// The validator registered for <c>Auth:Session</c>: <see cref="SessionAuthenticationOptionsValidator"/>,
/// plus a log entry when it rejects a value.
/// </summary>
/// <remarks>
/// <para>At startup a rejection stops the host (<c>ValidateOnStart</c>). On a reload it is easy to
/// miss: the options system throws out of the configuration's change callback, nothing reaches
/// <c>IOptionsMonitor.OnChange</c>, and the kernel keeps the last valid values (see
/// <see cref="Authentication.SessionIdentityCache.Settings"/>). This entry is how an operator learns that
/// an edit to <c>appsettings.json</c> did not take.</para>
/// </remarks>
internal sealed partial class SessionAuthenticationOptionsValidation(ILogger<SessionAuthenticationOptionsValidation> logger)
    : IValidateOptions<SessionAuthenticationOptions>
{
    private static readonly SessionAuthenticationOptionsValidator Generated = new();

    public ValidateOptionsResult Validate(string? name, SessionAuthenticationOptions options)
    {
        var result = Generated.Validate(name, options);
        if (result.Failed)
            SessionOptionsRejected(logger, SessionAuthenticationOptions.SectionName, result.FailureMessage);

        return result;
    }

    [LoggerMessage(
        EventId = 1101,
        Level = LogLevel.Error,
        Message = "Rejected the {Section} options: {Failures} At startup the host stops; on a reload the previous values stay in force.")]
    private static partial void SessionOptionsRejected(ILogger logger, string section, string failures);
}

/// <summary>
/// A <see cref="TimeSpan"/> between two limits, inclusive. Stands in for
/// <c>RangeAttribute(typeof(TimeSpan), …)</c>, whose constructor is <c>RequiresUnreferencedCode</c>
/// (it converts its limits through a <c>TypeConverter</c>) and would put a trim warning on every
/// property it decorates.
/// </summary>
/// <param name="minimum">Lower limit, <c>TimeSpan</c> invariant format ("c").</param>
/// <param name="maximum">Upper limit, <c>TimeSpan</c> invariant format ("c").</param>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class TimeSpanRangeAttribute(string minimum, string maximum) : ValidationAttribute
{
    public TimeSpan Minimum { get; } = TimeSpan.ParseExact(minimum, "c", CultureInfo.InvariantCulture);

    public TimeSpan Maximum { get; } = TimeSpan.ParseExact(maximum, "c", CultureInfo.InvariantCulture);

    public override bool IsValid(object? value)
        => value is TimeSpan span && span >= Minimum && span <= Maximum;

    public override string FormatErrorMessage(string name)
        => string.Create(CultureInfo.InvariantCulture, $"{name} must be between {Minimum:c} and {Maximum:c}.");

    /// <summary>Names the rejected value; the options validator prefixes the member name.</summary>
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        => IsValid(value)
            ? ValidationResult.Success
            : new ValidationResult(
                string.Create(CultureInfo.InvariantCulture, $"must be between {Minimum:c} and {Maximum:c}, not {value}."),
                validationContext.MemberName is { } member ? [member] : null);
}
