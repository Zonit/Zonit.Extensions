using Zonit.Extensions.Website.Cultures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Zonit.Extensions.Website;

/// <summary>
/// Per-Site configuration consumed by <c>app.UseWebsite&lt;TApp&gt;(o => …)</c>. A Site
/// is a mount-point: a URL prefix (<see cref="Directory"/>) under which a curated set
/// of <see cref="IWebsiteArea"/>s is exposed, with optional permission gating.
/// </summary>
/// <remarks>
/// <para>One host may declare any number of Sites — each call to
/// <c>app.UseWebsite&lt;TApp&gt;(o => …)</c> creates an isolated branch
/// (<c>MapWhen</c> + <c>UsePathBase</c>) with its own pipeline and its own
/// <c>MapRazorComponents&lt;TApp&gt;</c>. Areas may be re-used across Sites — the
/// same <c>AuthArea</c> instance can be mounted at <c>/</c> and <c>/admin</c> to
/// surface login/register pages under both paths.</para>
/// </remarks>
public class SiteOptions
{
    private WebsiteAreaRegistry? _registry;
    private readonly List<IWebsiteArea> _areas = [];
    private readonly List<Action<IApplicationBuilder>> _appHooks = [];
    private readonly List<Action<IApplicationBuilder>> _useHooks = [];
    private readonly List<Action<IEndpointRouteBuilder>> _endpointHooks = [];

    internal SiteOptions(WebsiteAreaRegistry registry)
    {
        _registry = registry;
    }

    /// <summary>
    /// Derivation ctor. Subclasses (e.g. <c>DashboardSiteOptions</c>) call this base
    /// without arguments — <see cref="Directory"/> is assigned by the framework when
    /// <c>UseWebsite&lt;TApp, TSiteOptions&gt;(directory, ...)</c> mounts the instance,
    /// so callers cannot accidentally fork the mount path away from the actual branch
    /// path-base. The registry is attached automatically by the same generic overload
    /// before <see cref="OnConfiguring"/> runs, so <see cref="AddArea{TArea}"/> is
    /// usable from the very first override hook.
    /// </summary>
    protected SiteOptions()
    {
    }

    /// <summary>
    /// Attaches the area registry to a <see cref="SiteOptions"/> instance built outside
    /// the framework (e.g. <c>DashboardSiteOptions</c> instantiated by <c>UseDashboard</c>).
    /// Idempotent — only the first registry sticks, so a derived host wiring the registry
    /// upfront can't be silently overwritten later. <see cref="AddArea{TArea}"/> needs
    /// the registry, so call this BEFORE running any configuration that touches areas.
    /// </summary>
    public void AttachRegistry(WebsiteAreaRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry ??= registry;
    }

    /// <summary>
    /// Template-method hook — runs once, AFTER <see cref="Directory"/> + registry are
    /// attached but BEFORE the consumer's <c>configure</c> lambda. Override in derived
    /// classes to seed implicit areas, install always-on hooks, or any other setup
    /// that must precede consumer customisation. The default is a no-op.
    /// </summary>
    /// <param name="services">
    /// Application-level <see cref="IServiceProvider"/> — typically used to resolve
    /// singletons that the override needs to populate (e.g. mount registries).
    /// </param>
    /// <remarks>
    /// <para>Only invoked through <see cref="WebsiteServiceCollectionExtensions.UseWebsite{TApp, TSiteOptions}"/>.
    /// Manual <c>new</c> + low-level <c>UseWebsite&lt;TApp&gt;(directory, site)</c>
    /// callers bypass this entry point and are expected to perform their own setup.</para>
    /// </remarks>
    protected virtual void OnConfiguring(IServiceProvider services)
    {
    }

    /// <summary>
    /// Template-method hook — runs once, AFTER the consumer's <c>configure</c> lambda.
    /// Override in derived classes to snapshot consumer-supplied state (e.g. final
    /// <see cref="Areas"/> list) into singletons or to add late hooks that must
    /// observe the fully-built configuration. The default is a no-op.
    /// </summary>
    /// <param name="services">
    /// Application-level <see cref="IServiceProvider"/> — same instance as
    /// <see cref="OnConfiguring"/>; typically used to resolve singletons that need a
    /// post-configuration write (e.g. <c>DashboardMountRegistry</c>).
    /// </param>
    protected virtual void OnConfigured(IServiceProvider services)
    {
    }

    /// <summary>Friend-only entry point used by <c>WebsiteServiceCollectionExtensions</c>.</summary>
    internal void InvokeOnConfiguring(IServiceProvider services) => OnConfiguring(services);

    /// <summary>Friend-only entry point used by <c>WebsiteServiceCollectionExtensions</c>.</summary>
    internal void InvokeOnConfigured(IServiceProvider services)
    {
        OnConfigured(services);

        // Each cookie setting is checked when it is set; the pair is checked here, once both are final,
        // so a renewal threshold longer than the lifetime fails the mount instead of every request.
        SlidingCookie.ValidateRenewAfter(Cultures.CookieRenewAfter, Cultures.CookieLifetime, "Cultures.CookieRenewAfter");
        SlidingCookie.ValidateRenewAfter(Appearance.CookieRenewAfter, Appearance.CookieLifetime, "Appearance.CookieRenewAfter");
    }

    /// <summary>
    /// URL prefix at which this Site is mounted as a strongly-typed
    /// <see cref="UrlPath"/> value object. <c>"/"</c> or <see cref="UrlPath.Empty"/>
    /// = root; otherwise a rooted segment such as <c>"/admin"</c>. Set via the first
    /// argument to <c>app.UseWebsite&lt;TApp&gt;("/", o => …)</c> — the string is
    /// implicitly converted to <see cref="UrlPath"/>. The setter is <c>internal</c>
    /// on purpose: only <c>UseWebsite&lt;TApp&gt;</c> assigns the mount path, so a
    /// consumer who hands a pre-built <see cref="SiteOptions"/> to
    /// <see cref="WebsiteServiceCollectionExtensions.UseWebsite{TApp}(WebApplication, UrlPath, SiteOptions)"/>
    /// can never desync <see cref="Directory"/> from the branch path-base.
    /// </summary>
    public UrlPath Directory { get; internal set; }

    /// <summary>
    /// Optional authorization policy required for any page rendered under
    /// <see cref="Directory"/>. <see langword="null"/> = anonymous access allowed
    /// (individual pages can still opt in via <c>[Authorize]</c> / <c>[RequirePermission]</c>).
    /// </summary>
    public string? Permission { get; set; }

    /// <summary>
    /// Blazor hosting mode for this Site. Different Sites may use different modes
    /// (e.g. public WebAssembly, admin Server) under the same host.
    /// </summary>
    public WebsiteMode Mode { get; set; } = WebsiteMode.Server;

    /// <summary>
    /// Settings declared in code. The <c>Website</c> configuration section is layered over these
    /// per key at runtime, so what a request actually sees comes from
    /// <see cref="SiteSettingsProvider.Current"/>, not from here.
    /// </summary>
    internal SiteSettings Defaults { get; } = new();

    /// <summary>
    /// Live settings resolver for this Site, attached by <c>UseWebsite</c>. <see langword="null"/>
    /// on a <see cref="SiteOptions"/> that was never mounted.
    /// </summary>
    internal SiteSettingsProvider? Settings { get; set; }

    /// <summary>
    /// Culture URL policy built for this Site by <c>UseWebsite</c>. Exposed through
    /// <see cref="ICurrentSite.UrlPolicy"/> so packages outside the kernel can build the same URLs.
    /// </summary>
    internal CultureUrlPolicy? UrlPolicy { get; set; }

    /// <summary>Localized-route table flattened from this Site.s areas by <c>UseWebsite</c>.</summary>
    internal LocalizedRouteTable? LocalizedRoutes { get; set; }

    /// <summary>
    /// Culture URL policy for this Site — whether the language leads the path, how it is spelled,
    /// and which languages may be indexed. Defaults to <see cref="CultureUrlStrategy.None"/>, so
    /// mounting a Site changes nothing about its URLs until the author opts in.
    /// </summary>
    /// <remarks>
    /// Routes whose path differs per language are <b>not</b> configured here — they are declared
    /// by the area that owns them, through <see cref="IWebsiteArea.Routes"/>.
    /// </remarks>
    public SiteCultureOptions Cultures { get; } = new();

    /// <summary>
    /// Colour-scheme plumbing for this Site's document shell — the root attribute, the cookie and
    /// the global identifier. Which scheme is the <em>default</em> is a tenant setting; see
    /// <see cref="AppearanceOptions"/>.
    /// </summary>
    public AppearanceOptions Appearance { get; } = new();

    /// <summary>
    /// Contents of this Site's document shell — fonts, stylesheets, scripts, meta tags and
    /// components rendered around the routed page by <c>AppBase</c>. Ignored when the Site
    /// supplies its own root component instead of deriving from <c>AppBase</c>.
    /// </summary>
    public DocumentOptions Document { get; } = new();

    /// <summary>
    /// Short links to the tenant's social profiles — <c>/instagram</c>, <c>/facebook</c>, one per
    /// named platform. On by default.
    /// </summary>
    /// <remarks>
    /// <para>Default-on because there is nothing to decide: the tenant is already resolved on every
    /// request, a platform it left blank answers <c>404</c>, and a page that happens to share a
    /// platform's name wins the route anyway
    /// (<see cref="Social.SocialLinkOptions.Order"/>). Asking a host to opt in would be asking it
    /// to repeat a decision it has already made by filling the setting in.</para>
    ///
    /// <code>
    /// o.Social.Enabled = false;   // no short links on this mount
    /// o.Social.Prefix  = "go";    // /go/instagram instead of /instagram
    /// </code>
    /// </remarks>
    public Social.SocialLinkOptions Social { get; } = new();

    /// <summary>
    /// Apple's ownership documents under <c>/.well-known/</c>. On by default; the search-engine
    /// meta tags need no configuration at all.
    /// </summary>
    public Verification.VerificationOptions Verification { get; } = new();

    // robots.txt, sitemap.xml and llms.txt are configured through SiteOptions.Indexing(...) in
    // Zonit.Extensions.Website.Sitemaps — one tree, because the three files have to agree with
    // each other and the kernel cannot enforce that from one of them.

    /// <inheritdoc cref="SiteSettings.Indexable"/>
    public bool? Indexable
    {
        get => Defaults.Indexable;
        set => Defaults.Indexable = value;
    }

    /// <summary>
    /// Resolves indexability: the explicit setting when present, otherwise "indexable unless this
    /// Site requires a permission".
    /// </summary>
    internal static bool ResolveIndexable(SiteSettings settings, string? permission)
        => settings.Indexable ?? permission is null;

    // ─── Per-Site middleware toggles (defaults match the ASP.NET Core template). ───

    /// <summary>
    /// HSTS header in non-Development environments. Idiomatic ASP.NET default.
    /// Disable for sites behind a TLS-terminating proxy that already sets the header.
    /// </summary>
    public bool Hsts { get; set; } = true;

    /// <summary>
    /// HTTP→HTTPS redirection (<c>UseHttpsRedirection</c>). Default <see langword="true"/> —
    /// matches the ASP.NET Core template. Set <see langword="false"/> for HTTP-only
    /// hosts (internal services, dev-only branches).
    /// </summary>
    public bool HttpsRedirection { get; set; } = true;

    /// <summary>
    /// Response compression middleware: Zstandard, brotli and gzip, preferred in that order when the
    /// client accepts several with the same q (all at their fastest level — responses are
    /// compressed per request).
    /// </summary>
    public bool Compression { get; set; } = true;

    /// <summary>
    /// Forwarded-headers middleware (<c>X-Forwarded-For</c> / <c>X-Forwarded-Proto</c>).
    /// Enable when running behind nginx / traefik / Aspire ingress.
    /// </summary>
    /// <remarks>
    /// The headers are trusted only from loopback and private networks (10/8, 172.16/12, 192.168/16,
    /// fc00::/7). Add a proxy elsewhere, such as Cloudflare's ranges, with
    /// <c>services.Configure&lt;ForwardedHeadersOptions&gt;(o =&gt; o.KnownIPNetworks.Add(IPNetwork.Parse("…")))</c>.
    /// </remarks>
    public bool Proxy { get; set; } = false;

    /// <summary>
    /// Token-based antiforgery (<c>UseAntiforgery()</c>) for form posts: forms render a
    /// <c>__RequestVerificationToken</c> and a post without a valid one is rejected with 400.
    /// </summary>
    /// <remarks>
    /// <para>.NET 11 also injects a header-based CSRF middleware (<c>Sec-Fetch-Site</c> /
    /// <c>Origin</c>) into every <c>WebApplication</c>. It runs before this one, and the token
    /// result is authoritative, so with this switch on the behaviour is exactly the token check.</para>
    ///
    /// <para>Off, a Site mounted at <c>"/"</c> is still protected — by the header check alone, with
    /// no tokens emitted. A Site mounted under a path is <b>not</b>: its branch is built before
    /// .NET 11 injects the middleware, and a static SSR form post there fails with
    /// "contains anti-forgery metadata, but a middleware was not found" — as it always has. Keep it
    /// on for any sub-mounted Site that renders forms.</para>
    /// </remarks>
    public bool AntiForgery { get; set; } = true;

    /// <summary>
    /// A form POST to a page that answers 400 — a stale tab whose antiforgery token no longer fits,
    /// or whose form is no longer rendered — is answered with 303 to the same page (or to the
    /// <c>Location</c> the page set) instead of the framework's bare 400 text. On by default.
    /// </summary>
    public bool StalePostRedirect { get; set; } = true;

    /// <summary>
    /// Adds baseline security response headers to every response from this Site:
    /// <c>X-Content-Type-Options: nosniff</c>, <c>X-Frame-Options: SAMEORIGIN</c>,
    /// <c>X-XSS-Protection: 1; mode=block</c>, <c>Referrer-Policy: strict-origin-when-cross-origin</c>,
    /// and masks the <c>Server</c> header. Cheap, idempotent, on by default —
    /// disable only when an upstream proxy already injects the equivalent set.
    /// </summary>
    public bool SecurityHeaders { get; set; } = true;

    /// <summary>
    /// Exception-handler path applied in non-Development environments.
    /// <see langword="null"/> disables (Developer Exception Page handles dev requests).
    /// </summary>
    public string? ExceptionHandlerPath { get; set; } = "/error";

    /// <summary>Areas mounted under this Site, in registration order.</summary>
    public IReadOnlyList<IWebsiteArea> Areas => _areas;

    internal const System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes PageMembers =
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All;

    /// <summary>
    /// The page this Site renders for "not found": an unmatched route, or a page that calls
    /// <c>NotFound()</c> (<see cref="PageBase"/>) or <c>NavigationManager.NotFound()</c>. Set it with
    /// <see cref="UseNotFoundPage{TPage}"/>.
    /// </summary>
    /// <remarks>
    /// Without one, static rendering still answers 404 through <see cref="ExceptionHandlerPath"/>'s
    /// status-code re-execution, but an interactive page that calls <c>NotFound()</c> shows the
    /// router's bare default text, and with <see cref="ExceptionHandlerPath"/> <see langword="null"/>
    /// the 404 has no body.
    /// </remarks>
    [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(PageMembers)]
    public Type? NotFoundPage { get; private set; }

    /// <summary>
    /// Renders <typeparamref name="TPage"/> with status 404 when a page is not found, in static and
    /// interactive rendering alike. The page needs a <c>@page</c> route of its own (the router
    /// requires one), for example <c>@page "/not-found"</c>.
    /// </summary>
    public SiteOptions UseNotFoundPage<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(PageMembers)] TPage>()
        where TPage : Microsoft.AspNetCore.Components.IComponent
    {
        NotFoundPage = typeof(TPage);
        return this;
    }

    /// <summary>
    /// Early-pipeline site hooks (run at the START of this branch, after PathBase /
    /// ICurrentSite stamping, BEFORE routing/auth). Used for middleware that must wrap
    /// every request from byte zero: ImageSharp, custom static-file pipelines,
    /// per-Site request rewriting.
    /// </summary>
    internal IReadOnlyList<Action<IApplicationBuilder>> AppHooks => _appHooks;

    /// <summary>
    /// Late-pipeline site hooks (run AFTER auth + Zonit hydrators, BEFORE endpoints).
    /// Used for middleware that needs an authenticated principal / hydrated workspace
    /// (custom permission guards, audit logging tied to identity).
    /// </summary>
    internal IReadOnlyList<Action<IApplicationBuilder>> UseHooks => _useHooks;

    /// <summary>Site-level endpoint hooks (run inside this branch's <c>UseEndpoints</c>).</summary>
    internal IReadOnlyList<Action<IEndpointRouteBuilder>> EndpointHooks => _endpointHooks;

    /// <summary>
    /// Mounts an Area in this Site. <typeparamref name="TArea"/> must have already been
    /// registered at services-time via
    /// <c>builder.Services.AddWebsite(o => o.AddArea&lt;TArea&gt;())</c> — otherwise the
    /// resolver throws with a clear diagnostic.
    /// </summary>
    public SiteOptions AddArea<TArea>() where TArea : class, IWebsiteArea
    {
        if (_registry is null)
            throw new InvalidOperationException(
                "SiteOptions has no attached WebsiteAreaRegistry. Construct it via the framework " +
                "(UseWebsite<TApp> / UseWebsite<TApp, TOptions>) rather than manually.");
        var area = _registry.Resolve<TArea>();
        if (_areas.Any(a => a.Key.Equals(area.Key, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                $"Area with key '{area.Key}' is already mounted on Site '{Directory}'.");
        _areas.Add(area);
        return this;
    }

    /// <summary>
    /// Early-pipeline hook — runs at the START of this Site's branch (after PathBase,
    /// before routing/auth). Use this to plug libraries that must wrap every request:
    /// <c>UseImageSharp()</c>, custom static-file pipelines, per-Site request rewriting.
    /// Multiple calls chain in registration order.
    /// </summary>
    public SiteOptions App(Action<IApplicationBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _appHooks.Add(configure);
        return this;
    }

    /// <summary>
    /// Late-pipeline hook — runs AFTER auth + Zonit hydrators, BEFORE endpoints.
    /// Use this for middleware that needs an authenticated identity / hydrated
    /// workspace (custom permission gates, identity-tied audit logging).
    /// </summary>
    public SiteOptions Use(Action<IApplicationBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _useHooks.Add(configure);
        return this;
    }

    /// <summary>
    /// Adds a Site-level endpoint hook (runs inside this branch's <c>UseEndpoints</c>,
    /// alongside <c>MapRazorComponents</c>). Useful for minimal-API endpoints scoped
    /// to this Site (per-Site health checks, Site-wide webhooks).
    /// </summary>
    public SiteOptions MapEndpoints(Action<IEndpointRouteBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _endpointHooks.Add(configure);
        return this;
    }

    /// <summary>
    /// Normalised path-base form: empty string for root, otherwise <c>/segment</c>
    /// (no trailing slash). Used internally to drive <c>app.UsePathBase(…)</c> and
    /// the <c>MapWhen</c> matcher.
    /// </summary>
    internal string NormalizedPathBase
    {
        get
        {
            if (!Directory.HasValue) return string.Empty;
            var v = Directory.Value.TrimEnd('/');
            if (v.Length == 0) return string.Empty;
            return v.StartsWith('/') ? v : "/" + v;
        }
    }
}
