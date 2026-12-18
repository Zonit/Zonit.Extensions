using System.Collections;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Zonit.Extensions.Website.SourceGenerators;

/// <summary>
/// An immutable array that compares by its elements, so a pipeline model holding one stays cacheable:
/// a record compares a <c>T[]</c> or a <c>List&lt;T&gt;</c> by reference and never hits the cache.
/// </summary>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
    where T : IEquatable<T>
{
    private readonly T[]? _items;

    public EquatableArray(T[]? items) => _items = items;

    /// <summary>Whether no array was given (as opposed to an empty one).</summary>
    public bool IsDefault => _items is null;

    public int Length => _items?.Length ?? 0;

    public T[]? AsArray() => _items;

    public bool Equals(EquatableArray<T> other)
    {
        if (_items is null || other._items is null)
            return _items is null && other._items is null;
        if (_items.Length != other._items.Length)
            return false;
        for (var i = 0; i < _items.Length; i++)
        {
            if (!_items[i].Equals(other._items[i]))
                return false;
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        if (_items is null)
            return 0;
        var hash = 17;
        foreach (var item in _items)
            hash = hash * 31 + (item?.GetHashCode() ?? 0);
        return hash;
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? [])).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public static implicit operator EquatableArray<T>(T[]? items) => new(items);

    public static implicit operator EquatableArray<T>(List<T> items) => new(items.ToArray());
}

/// <summary>A source location without the syntax tree, value-equal for the incremental cache.</summary>
internal sealed record LocationInfo(string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan)
{
    internal static LocationInfo? From(Location? location)
    {
        if (location is null || !location.IsInSource || location.SourceTree is null)
            return null;

        return new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
    }

    /// <summary>The start of a file that is not C# (a .razor AdditionalText), so the IDE can open it.</summary>
    internal static LocationInfo InFile(string path) => new(path, default, default);

    internal Location ToLocation() => Location.Create(FilePath, TextSpan, LineSpan);
}

/// <summary>
/// A diagnostic kept as data in a pipeline model; <see cref="Diagnostic"/> holds a syntax tree and
/// compares by reference, so it is built only in the output step.
/// </summary>
internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, LocationInfo? Location, string? First, string? Second)
{
    internal Diagnostic ToDiagnostic()
        => Diagnostic.Create(Descriptor, Location?.ToLocation() ?? Microsoft.CodeAnalysis.Location.None, First, Second);
}
