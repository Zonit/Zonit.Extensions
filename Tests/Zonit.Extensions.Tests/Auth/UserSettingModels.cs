using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Tests.Auth;

// The user settings generator runs on this assembly, so these compile only if its output does.

public enum ProductSort { Newest, Popular, Cheapest }

public sealed record ProductListSettings : IUserSetting
{
    public static string Key => "products.list";

    public ProductSort Sort { get; set; } = ProductSort.Newest;
    public int PageSize { get; set; } = 20;
    public ProductSort? Second { get; set; }
    public List<string> Columns { get; set; } = ["name"];
}

public sealed record NoteSettings : IUserSetting
{
    public static string Key => "notes.text";

    public string Text { get; set; } = "";
}

/// <summary>Every shape a [UserSetting] property may have.</summary>
public class ProductListModel
{
    [UserSetting]
    public string Search { get; set; } = "";

    [UserSetting("products.sort")]
    public ProductSort Sort { get; set; } = ProductSort.Popular;

    [UserSetting]
    public ProductListSettings List { get; set; } = new();

    [UserSetting("products.culture")]
    public Culture Language { get; set; } = new("en-us");

    [UserSetting("products.tags")]
    public HashSet<ProductSort> Tags { get; set; } = [];

    [UserSetting("products.days")]
    public int?[] Days { get; set; } = [];

    public IReadOnlyList<string> Items { get; set; } = [];
}

/// <summary>Remembers the inherited properties under its own name.</summary>
public sealed class ArchivedProductListModel : ProductListModel;
