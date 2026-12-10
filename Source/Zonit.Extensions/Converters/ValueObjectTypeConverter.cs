using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace Zonit.Extensions.Converters;

/// <summary>
/// Generic type converter for value objects that implement <see cref="IParsable{TSelf}"/>.
/// Enables automatic model binding and validation in Blazor/ASP.NET Core.
/// </summary>
/// <typeparam name="TValueObject">The value object type.</typeparam>
/// <remarks>
/// Reads with <see cref="IParsable{TSelf}.TryParse(string?, IFormatProvider?, out TSelf)"/>, called
/// directly through the static abstract interface member, and writes with <see cref="object.ToString"/>.
/// Only the optional public static <c>MinLength</c>/<c>MaxLength</c> fields, which shape the error
/// message, are still found by reflection.
/// </remarks>
public class ValueObjectTypeConverter<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] TValueObject> : TypeConverter
    where TValueObject : IParsable<TValueObject>
{
    private static readonly FieldInfo? MinLengthField = typeof(TValueObject).GetField("MinLength", BindingFlags.Public | BindingFlags.Static);
    private static readonly FieldInfo? MaxLengthField = typeof(TValueObject).GetField("MaxLength", BindingFlags.Public | BindingFlags.Static);

    private static readonly string TypeName = typeof(TValueObject).Name;

    /// <inheritdoc />
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
    {
        return sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
    }

    /// <inheritdoc />
    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string stringValue)
        {
            return base.ConvertFrom(context, culture, value);
        }

        if (TValueObject.TryParse(stringValue, culture, out var result))
        {
            return result;
        }

        throw new FormatException(GetValidationMessage(stringValue));
    }

    /// <inheritdoc />
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
    {
        return destinationType == typeof(string) || base.CanConvertTo(context, destinationType);
    }

    /// <inheritdoc />
    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && value is TValueObject valueObject)
        {
            return valueObject.ToString() ?? string.Empty;
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    /// <summary>
    /// Gets a validation message based on the value object's constraints.
    /// </summary>
    private static string GetValidationMessage(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return $"{TypeName} is required.";
        }

        var trimmed = value.Trim();

        if (MinLengthField?.GetValue(null) is int minLength &&
            MaxLengthField?.GetValue(null) is int maxLength)
        {
            if (trimmed.Length < minLength)
            {
                return $"{TypeName} must be at least {minLength} character{(minLength > 1 ? "s" : "")} long.";
            }

            if (trimmed.Length > maxLength)
            {
                return $"{TypeName} cannot exceed {maxLength} characters.";
            }
        }

        return $"{TypeName} is invalid.";
    }
}
