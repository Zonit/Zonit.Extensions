using Microsoft.AspNetCore.Components;
using System.Diagnostics.CodeAnalysis;

namespace Zonit.Extensions.Website;

/// <summary>Kind of asset reference emitted into the document.</summary>
public enum DocumentAssetKind
{
    /// <summary><c>&lt;link rel="stylesheet"&gt;</c> in the head.</summary>
    Stylesheet = 0,

    /// <summary><c>&lt;script&gt;</c> at the end of the body.</summary>
    Script = 1,
}

/// <param name="Kind">Stylesheet or script.</param>
/// <param name="Url">
/// Path or absolute URL. A relative path resolves against <c>&lt;base href&gt;</c>, which is what
/// keeps assets working under a non-root mount.
/// </param>
/// <param name="Fingerprint">
/// Whether to resolve the URL through the static-asset manifest for cache-busting. Absolute URLs
/// are never fingerprinted — the manifest only knows this application's own files.
/// </param>
/// <param name="Defer">Emits <c>defer</c> on a script.</param>
/// <param name="Async">Emits <c>async</c> on a script.</param>
public readonly record struct DocumentAsset(
    DocumentAssetKind Kind,
    string Url,
    bool Fingerprint = true,
    bool Defer = false,
    bool Async = false);

/// <param name="Name">Value for the <c>name</c> attribute, or the <c>property</c> attribute when <paramref name="IsProperty"/>.</param>
/// <param name="Content">Value for the <c>content</c> attribute.</param>
/// <param name="IsProperty">Emit <c>property=</c> instead of <c>name=</c> — the Open Graph convention.</param>
public readonly record struct DocumentMeta(string Name, string Content, bool IsProperty = false);

/// <param name="Origin">Absolute origin to open an early connection to.</param>
/// <param name="CrossOrigin">Emits <c>crossorigin</c> — required for font origins, harmful elsewhere.</param>
public readonly record struct DocumentPreconnect(string Origin, bool CrossOrigin = false);

/// <param name="Rel">Value for the <c>rel</c> attribute, for example <c>alternate</c>, <c>me</c> or <c>manifest</c>.</param>
/// <param name="Href">
/// Absolute URL, host-absolute path (<c>/feed.xml</c>), or a relative path, which is rooted at the Site's mount so it
/// has one address in every language.
/// </param>
/// <param name="Type">Value for the <c>type</c> attribute, for example <c>application/rss+xml</c>.</param>
/// <param name="Title">Value for the <c>title</c> attribute, for example the name of a feed.</param>
/// <param name="Sizes">Value for the <c>sizes</c> attribute, for example <c>180x180</c> on an <c>apple-touch-icon</c>.</param>
public readonly record struct DocumentLink(
    string Rel,
    string Href,
    string? Type = null,
    string? Title = null,
    string? Sizes = null);

/// <summary>
/// Declarative contents of a Site's document shell — the fonts, stylesheets, scripts, meta tags
/// and components that <c>AppBase</c> renders around the routed page.
/// </summary>
/// <remarks>
/// <para><b>Why this exists.</b> A hand-written <c>App.razor</c> is the file every project copies
/// once and then never revisits, and it is where the subtle mistakes accumulate: a
/// <c>&lt;base href&gt;</c> hard-coded to <c>/</c> that breaks the moment the Site is mounted
/// elsewhere, a stylesheet linked without fingerprinting so visitors keep a stale copy, a missing
/// scoped-CSS bundle that silently disables every <c>*.razor.css</c> in the application. None of
/// those announce themselves. Declaring the contents instead of the document lets the framework
/// get the structure right once.</para>
///
/// <para><b>Three layers, in increasing power.</b> Most needs are covered by the declarative
/// methods here. Anything that needs Razor — an analytics snippet, a consent banner, a
/// reconnection indicator — is a component registered through <see cref="AddHeadComponent{T}"/>
/// or <see cref="AddBodyEndComponent{T}"/>. Anything beyond that overrides a virtual on
/// <c>AppBase</c>, or abandons it entirely and passes its own root component to
/// <c>UseWebsite&lt;TApp&gt;</c>, exactly as before.</para>
///
/// <para>Nothing here emits a framework or product name into the markup. What ends up in the
/// document is what the Site declared, plus structural tags that name no library.</para>
/// </remarks>
public sealed class DocumentOptions : IDocumentAssets
{
    private readonly List<RenderFragment> _headComponents = [];
    private readonly List<RenderFragment> _bodyEndComponents = [];

    /// <summary>Favicon URL. <see langword="null"/> emits no icon link.</summary>
    /// <remarks>
    /// Left unset by default rather than pointed at a conventional path: linking a favicon that
    /// does not exist costs every visitor a 404 on every page, and a default cannot know whether
    /// the file is there.
    /// </remarks>
    public string? Favicon { get; set; }

    /// <summary>MIME type of <see cref="Favicon"/>, e.g. <c>"image/svg+xml"</c>.</summary>
    public string? FaviconType { get; set; }

    /// <summary>
    /// Emits <c>&lt;link rel="stylesheet"&gt;</c> for the host application's scoped-CSS bundle
    /// (<c>{ApplicationName}.styles.css</c>), when the build produced one.
    /// </summary>
    /// <remarks>
    /// On by default, and worth leaving on. Every <c>*.razor.css</c> in the application and in
    /// every referenced library compiles into that one file; a document that does not link it
    /// silently drops every scoped style in the project. The failure is invisible — components
    /// still render, Blazor still stamps its scope attributes, nothing 404s, nothing logs. It
    /// simply looks like the styling regressed. The link is skipped automatically when no bundle
    /// exists, so a project without scoped CSS pays nothing.
    /// </remarks>
    public bool ScopedStyles { get; set; } = true;

    /// <summary>
    /// File name of the scoped-CSS bundle, when it is not <c>{ApplicationName}.styles.css</c>.
    /// <see langword="null"/> (the default) derives it from the entry assembly.
    /// </summary>
    /// <remarks>
    /// <para>Set this only alongside <c>&lt;PackageId&gt;</c>, and always together with it. The
    /// bundle is emitted as <c>$(PackageId).styles.css</c> by the Razor SDK, so renaming the host
    /// project's <c>PackageId</c> — the one lever that keeps the application's own name out of a
    /// URL every visitor downloads — moves the file, while <c>ApplicationName</c> stays the
    /// assembly name and the derived lookup starts missing. The failure is the silent one this
    /// whole option exists to prevent: no 404, no log, every <c>*.razor.css</c> in the solution
    /// simply stops applying. A name set here that the manifest does not know logs a warning,
    /// because unlike the derived name it can never legitimately be absent.</para>
    /// </remarks>
    public string? ScopedCssBundleName { get; set; }

    /// <summary>Emits Blazor's <c>&lt;ImportMap /&gt;</c>. Required for JS module imports.</summary>
    /// <remarks>
    /// The map is generated from the static-asset manifest and therefore lists every JS asset the
    /// application serves, base path and all. It is the one part of the document that enumerates
    /// what is installed, so keeping a library's name out of it is a matter of the owning
    /// project's <c>StaticWebAssetBasePath</c>, not of anything that can be filtered here —
    /// a map key is the specifier an <c>import</c> actually uses, so rewriting keys without
    /// moving the files breaks module resolution.
    /// </remarks>
    public bool ImportMap { get; set; } = true;

    /// <summary>
    /// Layout key applied to pages that declare none — resolved through <c>ILayoutRegistry</c>,
    /// so it must have been registered with <c>services.AddWebsiteLayout&lt;T&gt;("key")</c>.
    /// <see langword="null"/> leaves pages to Blazor's own <c>[Layout]</c> handling.
    /// </summary>
    public string? DefaultLayoutKey { get; set; }

    /// <summary>Stylesheets and scripts, in registration order.</summary>
    public List<DocumentAsset> Assets { get; set; } = [];

    /// <summary>Additional meta tags.</summary>
    public List<DocumentMeta> Metas { get; set; } = [];

    /// <summary>Origins to preconnect to.</summary>
    public List<DocumentPreconnect> Preconnects { get; set; } = [];

    /// <summary>Additional <c>&lt;link&gt;</c> tags, in registration order.</summary>
    public List<DocumentLink> Links { get; set; } = [];

    /// <summary>Components rendered at the end of the head, in registration order.</summary>
    /// <remarks>
    /// Stored as fragments rather than <see cref="Type"/> values. A registered generic
    /// instantiation keeps the component and its parameters rooted for the trimmer, where a
    /// <c>Type</c> forwarded into <c>OpenComponent(int, Type)</c> loses that guarantee and has
    /// to be suppressed to compile clean.
    /// </remarks>
    public IReadOnlyList<RenderFragment> HeadComponents => _headComponents;

    /// <summary>Components rendered at the end of the body, in registration order.</summary>
    public IReadOnlyList<RenderFragment> BodyEndComponents => _bodyEndComponents;

    /// <summary>Adds a stylesheet to the head.</summary>
    /// <param name="url">Relative path (resolved against <c>&lt;base href&gt;</c>) or absolute URL.</param>
    /// <param name="fingerprint">
    /// Resolve through the static-asset manifest for cache-busting. Leave on for your own files;
    /// it is ignored for absolute URLs and is a no-op for paths the manifest does not know.
    /// </param>
    public DocumentOptions AddStylesheet(string url, bool fingerprint = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        Assets.Add(new DocumentAsset(DocumentAssetKind.Stylesheet, url, fingerprint));
        return this;
    }

    /// <summary>Adds a script at the end of the body.</summary>
    /// <param name="url">Relative path (resolved against <c>&lt;base href&gt;</c>) or absolute URL.</param>
    /// <param name="async">Emits <c>async</c>.</param>
    /// <param name="fingerprint">Resolve through the static-asset manifest for cache-busting.</param>
    /// <param name="defer">
    /// Emits <c>defer</c>. Harmless and usually correct, but note that a script at the end of the
    /// body is already past the parser — reach for it when the script is also referenced from
    /// the head, or when ordering against other deferred scripts matters.
    /// </param>
    public DocumentOptions AddScript(string url, bool defer = false, bool async = false, bool fingerprint = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        Assets.Add(new DocumentAsset(DocumentAssetKind.Script, url, fingerprint, defer, async));
        return this;
    }

    /// <summary>Adds a <c>&lt;meta name="…" content="…"&gt;</c> tag.</summary>
    /// <remarks>
    /// <para>For fixed, Site-wide values — <c>theme-color</c>, <c>apple-mobile-web-app-capable</c>, a
    /// verification token. Per-page metadata (title, description, canonical, Open Graph) belongs to
    /// <see cref="PageMeta"/> and is emitted by the page, not here.</para>
    /// <para>A second call with the same name (and the same <paramref name="isProperty"/>, case-insensitive) replaces
    /// the first, so a Site and an area cannot emit two contradicting <c>theme-color</c> tags; the last call wins.</para>
    /// </remarks>
    public DocumentOptions AddMeta(string name, string content, bool isProperty = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Metas.RemoveAll(m => m.IsProperty == isProperty && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
        Metas.Add(new DocumentMeta(name, content, isProperty));
        return this;
    }

    /// <summary>Adds a <c>&lt;link rel="…" href="…"&gt;</c> tag to the head.</summary>
    /// <remarks>
    /// For Site-wide links: a feed (<c>AddLink("alternate", "feed.xml", type: "application/rss+xml")</c>), an identity
    /// link (<c>AddLink("me", "https://mastodon.social/@acme")</c>), a web app manifest. Stylesheets, preconnects and
    /// the favicon have their own methods, and per-page links (canonical, <c>hreflang</c> alternates) are emitted by
    /// the page. The same <paramref name="rel"/> and <paramref name="href"/> twice is one tag.
    /// </remarks>
    /// <param name="rel">The <c>rel</c> attribute.</param>
    /// <param name="href">
    /// Absolute URL, host-absolute path, or a relative path, which is rooted at the Site's mount (as stylesheets are), so
    /// it is the same address in every language.
    /// </param>
    /// <param name="type">The <c>type</c> attribute, or <see langword="null"/>.</param>
    /// <param name="title">The <c>title</c> attribute, or <see langword="null"/>.</param>
    /// <param name="sizes">The <c>sizes</c> attribute, or <see langword="null"/>.</param>
    public DocumentOptions AddLink(string rel, string href, string? type = null, string? title = null, string? sizes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rel);
        ArgumentException.ThrowIfNullOrWhiteSpace(href);
        Links.RemoveAll(l => string.Equals(l.Rel, rel, StringComparison.OrdinalIgnoreCase) && string.Equals(l.Href, href, StringComparison.Ordinal));
        Links.Add(new DocumentLink(rel, href, type, title, sizes));
        return this;
    }

    /// <summary>Adds a <c>&lt;link rel="preconnect"&gt;</c>.</summary>
    /// <param name="origin">Absolute origin to open an early connection to.</param>
    /// <param name="crossOrigin">
    /// Required for font origins, which fetch anonymously — without it the browser opens a second
    /// connection and the preconnect was wasted.
    /// </param>
    public DocumentOptions AddPreconnect(string origin, bool crossOrigin = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(origin);
        Preconnects.Add(new DocumentPreconnect(origin, crossOrigin));
        return this;
    }

    /// <summary>Sets the favicon.</summary>
    public DocumentOptions SetFavicon(string url, string? type = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        Favicon = url;
        FaviconType = type;
        return this;
    }

    /// <summary>Renders <typeparamref name="T"/> at the end of the head.</summary>
    /// <remarks>
    /// The typed escape hatch for anything a link or meta tag cannot express — an analytics
    /// snippet, a structured-data block, a consent script. A component rather than a markup
    /// string, so it can inject services, read the tenant and be tested.
    /// </remarks>
    public DocumentOptions AddHeadComponent<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>() where T : IComponent
    {
        _headComponents.Add(Fragment<T>());
        return this;
    }

    /// <summary>Renders <typeparamref name="T"/> at the end of the body, after the framework scripts.</summary>
    public DocumentOptions AddBodyEndComponent<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>() where T : IComponent
    {
        _bodyEndComponents.Add(Fragment<T>());
        return this;
    }

    /// <summary>Adds a pre-built fragment to the head — for content assembled elsewhere.</summary>
    public DocumentOptions AddHeadContent(RenderFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        _headComponents.Add(fragment);
        return this;
    }

    /// <summary>Adds a pre-built fragment to the end of the body.</summary>
    public DocumentOptions AddBodyEndContent(RenderFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        _bodyEndComponents.Add(fragment);
        return this;
    }

    // ─── IDocumentAssets ───────────────────────────────────────────────────────────────────────
    //
    // Explicit, so the concrete methods keep returning DocumentOptions for a host chaining on the
    // Site, while an area chains on the narrow contribution surface. Pure forwarding: there is one
    // implementation of each behaviour, and the interface only restricts who can reach it.

    IDocumentAssets IDocumentAssets.AddStylesheet(string url, bool fingerprint)
        => AddStylesheet(url, fingerprint);

    IDocumentAssets IDocumentAssets.AddScript(string url, bool defer, bool async, bool fingerprint)
        => AddScript(url, defer, async, fingerprint);

    IDocumentAssets IDocumentAssets.AddMeta(string name, string content, bool isProperty)
        => AddMeta(name, content, isProperty);

    IDocumentAssets IDocumentAssets.AddPreconnect(string origin, bool crossOrigin)
        => AddPreconnect(origin, crossOrigin);

    IDocumentAssets IDocumentAssets.AddLink(string rel, string href, string? type, string? title, string? sizes)
        => AddLink(rel, href, type, title, sizes);

    IDocumentAssets IDocumentAssets.AddHeadComponent<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>()
        => AddHeadComponent<T>();

    IDocumentAssets IDocumentAssets.AddBodyEndComponent<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>()
        => AddBodyEndComponent<T>();

    IDocumentAssets IDocumentAssets.AddHeadContent(RenderFragment fragment)
        => AddHeadContent(fragment);

    IDocumentAssets IDocumentAssets.AddBodyEndContent(RenderFragment fragment)
        => AddBodyEndContent(fragment);

    private static RenderFragment Fragment<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>() where T : IComponent
        => builder =>
        {
            builder.OpenComponent<T>(0);
            builder.CloseComponent();
        };

    /// <summary>
    /// Deep copy of the declarative parts, with the registered components carried across by
    /// reference.
    /// </summary>
    /// <remarks>
    /// Components cannot be named in JSON, so a configuration reload has nothing to say about
    /// them; copying the same fragments forward is what keeps an analytics snippet registered in
    /// code from vanishing the first time an operator edits an unrelated key.
    /// </remarks>
    internal DocumentOptions Clone()
    {
        var clone = new DocumentOptions
        {
            Favicon = Favicon,
            FaviconType = FaviconType,
            ScopedStyles = ScopedStyles,
            ScopedCssBundleName = ScopedCssBundleName,
            ImportMap = ImportMap,
            DefaultLayoutKey = DefaultLayoutKey,
            Assets = [.. Assets],
            Metas = [.. Metas],
            Preconnects = [.. Preconnects],
            Links = [.. Links],
        };

        clone._headComponents.AddRange(_headComponents);
        clone._bodyEndComponents.AddRange(_bodyEndComponents);
        return clone;
    }
}
