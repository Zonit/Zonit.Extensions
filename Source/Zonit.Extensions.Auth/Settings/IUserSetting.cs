namespace Zonit.Extensions.Auth;

/// <summary>
/// A setting the application remembers for each signed-in user: a small model with a fixed key.
/// </summary>
/// <remarks>
/// <code>
/// public sealed record ProductListSettings : IUserSetting
/// {
///     public static string Key => "products.list";
///
///     public ProductSort Sort { get; set; } = ProductSort.Newest;
///     public int PageSize { get; set; } = 20;
/// }
/// </code>
/// <para>The property initializers are the defaults: a user who saved nothing gets them, and a property
/// added later gets its own default for users who saved before. The class needs a public parameterless
/// constructor.</para>
/// <para>Read and write it with <see cref="IAuthenticatedProvider.GetSettingAsync{TSetting}"/> and
/// <see cref="IAuthenticatedProvider.SetSettingAsync{TSetting}"/>, or put it on a page's view model with
/// <see cref="UserSettingAttribute"/>.</para>
/// </remarks>
public interface IUserSetting
{
    /// <summary>
    /// The name the value is stored under: lowercase letters, digits, <c>.</c>, <c>-</c> and <c>_</c>, at
    /// most 200 characters, starting with the plugin's name (<c>products.list</c>). It is what ties a
    /// stored value to the class, so the class and its namespace can be renamed but the key cannot.
    /// </summary>
    static abstract string Key { get; }
}
