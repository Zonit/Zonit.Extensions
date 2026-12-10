namespace Zonit.Extensions.Auth.Repositories;

internal sealed class AuthenticatedRepository : IAuthenticatedRepository
{
    private Identity _current = Identity.Empty;

    public Identity Current => _current;

    /// <inheritdoc />
    public event Action? OnChange;

    /// <inheritdoc />
    public void Initialize(Identity identity)
    {
        var changed = !SameSnapshot(_current, identity);
        _current = identity;
        if (changed)
            OnChange?.Invoke();
    }

    // Identity.Equals compares the id alone — right for "is this the same actor", wrong for "did
    // anything an AuthorizeView depends on change". A granted role or a renamed user must notify,
    // or a long-lived Blazor circuit keeps rendering the old permissions. Order-insensitive: a
    // source that returns the same roles in a different order has not changed anything.
    private static bool SameSnapshot(Identity a, Identity b)
        => a.Id == b.Id
           && a.Name.Equals(b.Name)
           && SameSet(a.Roles.AsSpan(), b.Roles.AsSpan())
           && SameSet(a.Permissions.AsSpan(), b.Permissions.AsSpan());

    private static bool SameSet<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b) where T : IEquatable<T>
    {
        if (a.Length != b.Length)
            return false;

        foreach (var item in a)
        {
            if (!b.Contains(item))
                return false;
        }

        foreach (var item in b)
        {
            if (!a.Contains(item))
                return false;
        }

        return true;
    }
}
