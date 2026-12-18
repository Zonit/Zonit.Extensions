using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>What kind of thing owns a record. Stored as a byte: the values never change.</summary>
public enum OwnerKind : byte
{
    /// <summary>No owner (<see cref="Owner.Empty"/>).</summary>
    None = 0,

    /// <summary>A user (<see cref="Identity"/>).</summary>
    User = 1,

    /// <summary>An organization (<see cref="Organization"/>).</summary>
    Organization = 2,

    /// <summary>A project (<see cref="Project"/>).</summary>
    Project = 3,
}

/// <summary>
/// The one owner of a record: a user, an organization or a project. A wallet owned by a user or by an
/// organization, a document owned by a project — one value instead of several nullable id columns of
/// which exactly one may be set.
/// </summary>
/// <remarks>
/// <para><b>What it is not.</b> A record that belongs to a project <i>and</i> its organization and was
/// written by a user carries three facts, not one owner: keep those as <see cref="Organization"/>,
/// <see cref="Project"/> and <see cref="Identity"/>. The hierarchy (a project belongs to an organization,
/// or sometimes to a user) is resolved by the Projects and Organizations services, never encoded here.</para>
/// <para><b>Storage.</b> Two columns, the kind (<c>tinyint</c>) and the id, with one index on both;
/// Zonit.Database maps it that way by convention. GUIDs are globally unique, so the pair needs no hash.
/// Read a stored pair with <see cref="FromStorage(OwnerKind, Guid)"/>.</para>
/// <para><b>Text.</b> <c>user:{guid}</c>, <c>organization:{guid}</c> or <c>project:{guid}</c> — the form
/// for URLs, JSON and logs. <see cref="Empty"/> is <c>""</c>.</para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<Owner>))]
[JsonConverter(typeof(OwnerJsonConverter))]
public readonly struct Owner : IEquatable<Owner>, ISpanParsable<Owner>, ISpanFormattable
{
    private const string UserPrefix = "user:";
    private const string OrganizationPrefix = "organization:";
    private const string ProjectPrefix = "project:";

    /// <summary>No owner. Equal to <c>default</c>.</summary>
    public static readonly Owner Empty = default;

    /// <summary>
    /// Creates an owner of <paramref name="kind"/> with <paramref name="id"/>. <see cref="OwnerKind.None"/>
    /// with <see cref="Guid.Empty"/> is <see cref="Empty"/> (a row with no owner reads back through this).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not User, Organization or Project.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
    public Owner(OwnerKind kind, Guid id)
    {
        if (kind == OwnerKind.None && id == Guid.Empty)
            return;
        if (kind is not (OwnerKind.User or OwnerKind.Organization or OwnerKind.Project))
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "An owner is a user, an organization or a project.");
        if (id == Guid.Empty)
            throw new ArgumentException("An owner needs a non-empty id.", nameof(id));

        Kind = kind;
        Id = id;
    }

    /// <summary>The kind of owner; <see cref="OwnerKind.None"/> for <see cref="Empty"/>.</summary>
    public OwnerKind Kind { get; }

    /// <summary>The owner's id; <see cref="Guid.Empty"/> for <see cref="Empty"/>.</summary>
    public Guid Id { get; }

    /// <summary>Whether there is an owner.</summary>
    public bool HasValue => Kind != OwnerKind.None;

    /// <summary>Whether a user owns the record.</summary>
    public bool IsUser => Kind == OwnerKind.User;

    /// <summary>Whether an organization owns the record.</summary>
    public bool IsOrganization => Kind == OwnerKind.Organization;

    /// <summary>Whether a project owns the record.</summary>
    public bool IsProject => Kind == OwnerKind.Project;

    /// <summary>A user as the owner.</summary>
    public static Owner User(Guid id) => new(OwnerKind.User, id);

    /// <summary>An organization as the owner.</summary>
    public static Owner Organization(Guid id) => new(OwnerKind.Organization, id);

    /// <summary>A project as the owner.</summary>
    public static Owner Project(Guid id) => new(OwnerKind.Project, id);

    /// <summary>The signed-in user, the selected organization or project as the owner; Empty when it has no id.</summary>
    public static implicit operator Owner(Identity identity) => identity.HasValue ? User(identity.Id) : Empty;

    /// <inheritdoc cref="op_Implicit(Identity)"/>
    public static implicit operator Owner(Zonit.Extensions.Organization organization) => organization.HasValue ? Organization(organization.Id) : Empty;

    /// <inheritdoc cref="op_Implicit(Identity)"/>
    public static implicit operator Owner(Zonit.Extensions.Project project) => project.HasValue ? Project(project.Id) : Empty;

    /// <summary>
    /// Reads the two stored columns. Never throws: an unknown kind or an empty id reads as <see cref="Empty"/>.
    /// </summary>
    public static Owner FromStorage(OwnerKind kind, Guid id)
        => kind is OwnerKind.User or OwnerKind.Organization or OwnerKind.Project && id != Guid.Empty
            ? new Owner(kind, id)
            : Empty;

    /// <summary>Reads the stored text form. Never throws: anything else reads as <see cref="Empty"/>.</summary>
    public static Owner FromStorage(string? value) => TryParse(value, null, out var owner) ? owner : Empty;

    /// <inheritdoc />
    public bool Equals(Owner other) => Kind == other.Kind && Id == other.Id;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Owner other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Kind, Id);

    public static bool operator ==(Owner left, Owner right) => left.Equals(right);

    public static bool operator !=(Owner left, Owner right) => !left.Equals(right);

    /// <summary><c>user:{guid}</c>, <c>organization:{guid}</c>, <c>project:{guid}</c>, or <c>""</c>.</summary>
    public override string ToString() => HasValue ? string.Concat(Prefix(Kind), Id.ToString("D")) : string.Empty;

    /// <inheritdoc />
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString();

    /// <inheritdoc />
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        charsWritten = 0;
        if (!HasValue)
            return true;

        var prefix = Prefix(Kind);
        if (destination.Length < prefix.Length + 36)
            return false;

        prefix.CopyTo(destination);
        Id.TryFormat(destination[prefix.Length..], out var written, "D");
        charsWritten = prefix.Length + written;
        return true;
    }

    private static string Prefix(OwnerKind kind) => kind switch
    {
        OwnerKind.User => UserPrefix,
        OwnerKind.Organization => OrganizationPrefix,
        _ => ProjectPrefix,
    };

    /// <inheritdoc />
    public static Owner Parse(string s, IFormatProvider? provider)
        => TryParse(s, provider, out var owner) ? owner : throw new FormatException($"'{s}' is not an owner (user:, organization: or project: and a Guid).");

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Owner result)
        => TryParse(s.AsSpan(), provider, out result);

    /// <inheritdoc />
    public static Owner Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
        => TryParse(s, provider, out var owner) ? owner : throw new FormatException("Not an owner (user:, organization: or project: and a Guid).");

    /// <summary>
    /// Reads <c>user:{guid}</c>, <c>organization:{guid}</c> or <c>project:{guid}</c>; the prefix is
    /// case-insensitive, the Guid in any standard format but not empty.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Owner result)
    {
        result = Empty;
        s = s.Trim();

        var colon = s.IndexOf(':');
        if (colon <= 0)
            return false;

        var kind = s[..colon] switch
        {
            var k when k.Equals("user", StringComparison.OrdinalIgnoreCase) => OwnerKind.User,
            var k when k.Equals("organization", StringComparison.OrdinalIgnoreCase) => OwnerKind.Organization,
            var k when k.Equals("project", StringComparison.OrdinalIgnoreCase) => OwnerKind.Project,
            _ => OwnerKind.None,
        };

        if (kind == OwnerKind.None || !Guid.TryParse(s[(colon + 1)..], out var id) || id == Guid.Empty)
            return false;

        result = new Owner(kind, id);
        return true;
    }
}

/// <summary>
/// JSON converter for <see cref="Owner"/>: the text form <c>user:{guid}</c>. <c>null</c> and blank text
/// read as <see cref="Owner.Empty"/>; anything else that is not an owner throws <see cref="JsonException"/>.
/// <see cref="Owner.Empty"/> is written as <c>null</c>.
/// </summary>
public sealed class OwnerJsonConverter : JsonConverter<Owner>
{
    /// <inheritdoc />
    public override Owner Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return Owner.Empty;
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Cannot read Owner from a JSON {reader.TokenType}; expected a string.");

        var text = reader.GetString();
        if (string.IsNullOrWhiteSpace(text))
            return Owner.Empty;

        return Owner.TryParse(text, null, out var owner) ? owner : throw new JsonException("Invalid Owner.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Owner value, JsonSerializerOptions options)
    {
        if (value.HasValue)
            writer.WriteStringValue(value.ToString());
        else
            writer.WriteNullValue();
    }
}
