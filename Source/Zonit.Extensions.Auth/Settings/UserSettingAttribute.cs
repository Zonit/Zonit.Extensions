namespace Zonit.Extensions.Auth;

/// <summary>
/// Remembers a view-model property for the signed-in user: the page loads it before
/// <c>LoadAsync</c> and saves it when the user changes it.
/// </summary>
/// <remarks>
/// <code>
/// public sealed class ListViewModel
/// {
///     [UserSetting]                          // key: the view model's full name + ".Search"
///     public string Search { get; set; } = "";
///
///     [UserSetting("products.sort")]         // survives renaming the class or the property
///     public ProductSort Sort { get; set; } = ProductSort.Newest;
///
///     [UserSetting]                          // key: ProductListSettings.Key
///     public ProductListSettings List { get; set; } = new();
/// }
/// </code>
/// <para>Works on the view model of <c>PageViewBase&lt;T&gt;</c> and <c>PageEditBase&lt;T&gt;</c> in
/// <c>Zonit.Extensions.Website</c>. The property needs a public getter and a public <c>set</c>, and the view
/// model a public parameterless constructor.</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property)]
public sealed class UserSettingAttribute : Attribute
{
    /// <summary>
    /// Stores the property under the view model's full name and the property's name, or, when its type is an
    /// <see cref="IUserSetting"/>, under that type's key.
    /// </summary>
    public UserSettingAttribute()
    {
    }

    /// <summary>Stores the property under <paramref name="key"/> (see <see cref="IUserSetting.Key"/>).</summary>
    public UserSettingAttribute(string key) => Key = key;

    /// <summary>The key given in code, or <see langword="null"/> for the default one.</summary>
    public string? Key { get; }
}
