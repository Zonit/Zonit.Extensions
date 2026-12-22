using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Zonit.Extensions.Cultures;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Organizations;
using Zonit.Extensions.Projects;
using Zonit.Extensions.Tenants;

namespace Zonit.Extensions.Website;

public abstract class ExtensionsBase : Base
{
    private readonly Dictionary<Type, IDisposable> _optionsMonitorSubscriptions = new();

    [Inject]
    private IServiceProvider ServiceProvider { get; set; } = default!;

    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;

    private string? _assetBase;

    /// <summary>
    /// Asset URLs rooted at the Site's mount, with no culture segment — what
    /// <c>@Assets["_content/acme/logo.png"]</c> resolves to inside any component deriving from
    /// this class.
    /// </summary>
    /// <remarks>
    /// <para><b>Deliberately hides <see cref="ComponentBase.Assets"/>.</b> The base property is not
    /// virtual, and the value it returns is base-relative by contract, so under
    /// <c>&lt;base href="/pl/"&gt;</c> every file it names acquires one URL per language: separate
    /// cache entries in every intermediary, separately indexable images, and a second download of
    /// a file the browser already holds. Pages keep the culture because their address is part of
    /// what they say; files do not.</para>
    ///
    /// <para>Markup binds to the most derived member, so <c>@Assets[…]</c> in a component whose
    /// <c>@inherits</c> reaches this class picks this up with no change at the call site. Code that
    /// deliberately casts to <see cref="ComponentBase"/> still sees the framework's own collection
    /// — hiding cannot be virtual dispatch, and pretending otherwise would be worse than saying
    /// so.</para>
    ///
    /// <para>The mount is resolved once per component and reused; the struct itself is free.</para>
    /// </remarks>
    protected new AssetPaths Assets
        => new(base.Assets, _assetBase ??= AssetBaseResolver.Resolve(
            ServiceProvider.GetService<IHttpContextAccessor>()?.HttpContext,
            Navigation,
            ServiceProvider.GetService<ICurrentSite>()?.UrlPolicy));

    /// <summary>
    /// Whether this component manages the breadcrumbs:
    /// <c>true</c> sets them to <see cref="Breadcrumbs"/>, <c>false</c> leaves them as they are (modals),
    /// <c>null</c> clears them.
    /// </summary>
    protected virtual bool? ShowBreadcrumbs { get; } = false;

    /// <summary>The breadcrumbs to show when <see cref="ShowBreadcrumbs"/> is <c>true</c>.</summary>
    protected virtual List<BreadcrumbsModel>? Breadcrumbs { get; }

    // Services resolved on first use; the event handlers are kept so Dispose unsubscribes the same delegates.
    private ICultureProvider? _culture;
    private IWorkspaceProvider? _workspace;
    private ICatalogProvider? _catalog;
    private IAuthenticatedProvider? _authenticated;
    private IBreadcrumbsProvider? _breadcrumbs;
    private ITenantProvider? _tenant;
    private IToastProvider? _toast;
    private ICookieProvider? _cookie;
    private ILayoutContext? _layoutContext;
    private readonly Action _cultureChanged;
    private readonly Action _breadcrumbsChanged;
    private readonly Action _workspaceChanged;
    private readonly Action _catalogChanged;
    private readonly Action _tenantChanged;
    private readonly Action _authenticationChanged;

    /// <summary>Translations for the current culture. A culture change re-renders the component.</summary>
    protected ICultureProvider Culture
    {
        get
        {
            if (_culture is null)
            {
                _culture = GetService<ICultureProvider>();
                _culture.OnChange += _cultureChanged;
            }
            return _culture;
        }
    }

    /// <summary>The selected organization. A change re-runs <see cref="OnRefreshAsync"/>.</summary>
    protected IWorkspaceProvider Workspace
    {
        get
        {
            if (_workspace is null)
            {
                _workspace = GetService<IWorkspaceProvider>();
                _workspace.OnChange += _workspaceChanged;
            }
            return _workspace;
        }
    }

    /// <summary>The selected project. A change re-runs <see cref="OnRefreshAsync"/>.</summary>
    protected ICatalogProvider Catalog
    {
        get
        {
            if (_catalog is null)
            {
                _catalog = GetService<ICatalogProvider>();
                _catalog.OnChange += _catalogChanged;
            }
            return _catalog;
        }
    }

    /// <summary>
    /// The signed-in identity. A sign-in, sign-out or a change of name, roles or permissions re-runs
    /// <see cref="OnRefreshAsync"/> with <see cref="RefreshReason.Authentication"/>.
    /// </summary>
    protected IAuthenticatedProvider Authenticated
    {
        get
        {
            if (_authenticated is null)
            {
                _authenticated = GetService<IAuthenticatedProvider>();
                _authenticated.OnChange += _authenticationChanged;
            }
            return _authenticated;
        }
    }

    /// <summary>The breadcrumbs. A change re-renders the component.</summary>
    protected IBreadcrumbsProvider BreadcrumbsProvider
    {
        get
        {
            if (_breadcrumbs is null)
            {
                _breadcrumbs = GetService<IBreadcrumbsProvider>();
                _breadcrumbs.OnChange += _breadcrumbsChanged;
            }
            return _breadcrumbs;
        }
    }

    /// <summary>Toast notifications.</summary>
    protected IToastProvider Toast => _toast ??= GetService<IToastProvider>();

    /// <summary>Request cookies.</summary>
    protected ICookieProvider Cookie => _cookie ??= GetService<ICookieProvider>();

    /// <summary>
    /// Current tenant + per-domain settings (Site, Theme, Maintenance, etc.).
    /// A tenant switch (e.g. admin impersonation in multi-site mode) re-runs <see cref="OnRefreshAsync"/>.
    /// </summary>
    protected ITenantProvider Tenant
    {
        get
        {
            if (_tenant is null)
            {
                _tenant = GetService<ITenantProvider>();
                _tenant.OnChange += _tenantChanged;
            }
            return _tenant;
        }
    }

    /// <summary>
    /// Per-circuit dynamic layout-override channel. Exposed as <c>protected</c> so
    /// <see cref="PageBase"/> can surface a typed <c>LayoutKey</c> property without
    /// reaching back into the DI container. No <c>OnChange</c> subscription here:
    /// the layout transition is consumed by <c>ZonitRouteView</c>, not by the page
    /// itself.
    /// </summary>
    protected ILayoutContext LayoutContext => _layoutContext ??= GetService<ILayoutContext>();

    private CancellationTokenSource? _refresh;

    protected ExtensionsBase()
    {
        _cultureChanged = () => QueueRefresh(RefreshReason.Culture);
        _breadcrumbsChanged = () => QueueRefresh(RefreshReason.Breadcrumbs);
        _workspaceChanged = () => QueueRefresh(RefreshReason.Workspace);
        _catalogChanged = () => QueueRefresh(RefreshReason.Catalog);
        _tenantChanged = () => QueueRefresh(RefreshReason.Tenant);
        _authenticationChanged = () => QueueRefresh(RefreshReason.Authentication);
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();

        if (ShowBreadcrumbs == true)
            BreadcrumbsProvider.Initialize(this.Breadcrumbs);
        else if (ShowBreadcrumbs == null)
            BreadcrumbsProvider.Initialize(null);
    }

    private protected T GetService<T>() where T : class
        => ServiceProvider.GetRequiredService<T>();

    /// <summary>
    /// The current <typeparamref name="TModel"/> options. A configuration reload re-runs
    /// <see cref="OnRefreshAsync"/> with <see cref="RefreshReason.Options"/>.
    /// </summary>
    /// <remarks>
    /// Resolving <c>IOptionsMonitor&lt;TModel&gt;</c> does not bind anything; binding happens where the
    /// options are configured (<c>services.Configure&lt;TModel&gt;(section)</c>), which is where trimming
    /// and AOT warnings belong.
    /// </remarks>
    protected TModel Options<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TModel>() where TModel : class
    {
        var monitor = ServiceProvider.GetRequiredService<IOptionsMonitor<TModel>>();

        if (!_optionsMonitorSubscriptions.ContainsKey(typeof(TModel)))
        {
            var subscription = monitor.OnChange((_, _) => QueueRefresh(RefreshReason.Options));
            if (subscription is not null)
                _optionsMonitorSubscriptions[typeof(TModel)] = subscription;
        }

        return monitor.CurrentValue;
    }

    /// <summary>
    /// The translation of <paramref name="content"/> as plain text. Razor HTML-encodes it.
    /// </summary>
    public string T(string content, params object[] args)
        => Culture.Translate(content, args).ToString();

    /// <summary>
    /// The translation of <paramref name="content"/> as HTML. The template (the key and its
    /// translations) is trusted markup; every argument is HTML-encoded, except a
    /// <see cref="MarkupString"/>, which is inserted as it is.
    /// </summary>
    /// <remarks>
    /// <para>Arguments usually carry user data (an e-mail address, a name) into a sentence with
    /// markup, so encoding them is what keeps a translated sentence from being an XSS sink.</para>
    /// <code>
    /// @TM("We sent a code to {0}.", email)                                   // email is encoded
    /// @TM("Read the {0}terms{1}.", (MarkupString)"&lt;a href=\"terms\"&gt;", (MarkupString)"&lt;/a&gt;")
    /// </code>
    /// Numbers and dates are formatted with the current culture, as in <see cref="T"/>.
    /// </remarks>
    public MarkupString TM(string content, params object?[] args)
    {
        var template = Culture.Translate(content).Value;
        if (args is null || args.Length == 0)
            return new(template);

        var culture = Culture.Current.ToCultureInfo() ?? System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            return new(string.Format(new HtmlArgumentFormatter(culture), template, args));
        }
        catch (FormatException)
        {
            return new(template);
        }
    }

    /// <summary>Formats each argument with the culture, then HTML-encodes it (a MarkupString stays as it is).</summary>
    private sealed class HtmlArgumentFormatter(System.Globalization.CultureInfo culture) : IFormatProvider, ICustomFormatter
    {
        private static readonly System.Text.Encodings.Web.HtmlEncoder Encoder =
            System.Text.Encodings.Web.HtmlEncoder.Create(System.Text.Unicode.UnicodeRanges.All);

        public object? GetFormat(Type? formatType)
            => formatType == typeof(ICustomFormatter) ? this : culture.GetFormat(formatType);

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) => arg switch
        {
            null => string.Empty,
            MarkupString markup => markup.Value,
            IFormattable formattable => Encoder.Encode(formattable.ToString(format, culture)),
            _ => Encoder.Encode(arg.ToString() ?? string.Empty),
        };
    }

    /// <summary>
    /// Returns the <see cref="Translation"/> value object directly, for call sites that want
    /// to inspect <c>IsEmpty</c> or pass it through equality checks.
    /// </summary>
    public Translation Translate(string content, params object[] args)
        => Culture.Translate(content, args);

    /// <summary>
    /// Runs when something the component depends on changes: the culture, the breadcrumbs, the
    /// selected organization or project, the tenant, the signed-in identity or an
    /// <see cref="Options{TModel}"/> value. The component re-renders afterwards.
    /// </summary>
    /// <remarks>
    /// <para>Runs on the renderer's dispatcher, one at a time: a new change cancels
    /// <paramref name="cancellationToken"/> of the refresh still running, so an older load can never
    /// overwrite a newer one. An exception reaches the nearest <c>ErrorBoundary</c>.</para>
    /// <para>The default re-runs <see cref="Base.OnInitializedAsync(CancellationToken)"/> for a data
    /// change and does nothing for <see cref="RefreshReason.Culture"/> and
    /// <see cref="RefreshReason.Breadcrumbs"/>, which only re-render.</para>
    /// </remarks>
    protected virtual Task OnRefreshAsync(RefreshReason reason, CancellationToken cancellationToken)
        => reason is RefreshReason.Culture or RefreshReason.Breadcrumbs
            ? Task.CompletedTask
            : OnInitializedAsync(cancellationToken);

    private void QueueRefresh(RefreshReason reason)
    {
        if (ComponentToken.IsCancellationRequested)
            return;

        // Provider events arrive on any thread (IOptionsMonitor raises on the reload thread): marshal
        // to the dispatcher before touching component state.
        _ = InvokeAsync(() => RefreshAsync(reason));
    }

    private async Task RefreshAsync(RefreshReason reason)
    {
        if (ComponentToken.IsCancellationRequested)
            return;

        _refresh?.Cancel();
        using var refresh = CancellationTokenSource.CreateLinkedTokenSource(ComponentToken);
        _refresh = refresh;

        try
        {
            await OnRefreshAsync(reason, refresh.Token);

            if (!refresh.IsCancellationRequested)
                StateHasChanged();
        }
        catch (OperationCanceledException) when (refresh.IsCancellationRequested)
        {
            // Superseded by a newer change, or the component is gone.
        }
        catch (Exception ex)
        {
            await DispatchExceptionAsync(ex);
        }
        finally
        {
            if (ReferenceEquals(_refresh, refresh))
                _refresh = null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            if (_culture is not null) _culture.OnChange -= _cultureChanged;
            if (_workspace is not null) _workspace.OnChange -= _workspaceChanged;
            if (_catalog is not null) _catalog.OnChange -= _catalogChanged;
            if (_authenticated is not null) _authenticated.OnChange -= _authenticationChanged;
            if (_breadcrumbs is not null) _breadcrumbs.OnChange -= _breadcrumbsChanged;
            if (_tenant is not null) _tenant.OnChange -= _tenantChanged;
            foreach (var subscription in _optionsMonitorSubscriptions.Values)
                subscription.Dispose();
            _optionsMonitorSubscriptions.Clear();
        }

        base.Dispose(disposing);
    }
}
