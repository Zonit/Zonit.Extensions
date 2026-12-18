namespace Zonit.Extensions.Auth;

public class UserModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayRole { get; set; } = "User";
    public string? Avatar { get; set; }

    /// <summary>
    /// <see cref="FirstName"/> and <see cref="LastName"/> joined by a space, either one alone, or
    /// <see langword="null"/> when both are blank — never <c>" "</c>.
    /// </summary>
    public string? FullName => (string.IsNullOrWhiteSpace(FirstName), string.IsNullOrWhiteSpace(LastName)) switch
    {
        (false, false) => $"{FirstName!.Trim()} {LastName!.Trim()}",
        (false, true) => FirstName!.Trim(),
        (true, false) => LastName!.Trim(),
        _ => null,
    };

    public string? FirstName { get; set; }
    public string? LastName { get; set; }

    public List<string> Policy { get; set; } = [];
    public List<string> Roles { get; set; } = [];

    public List<CredentialModel> Credentials { get; set; } = [];
}
