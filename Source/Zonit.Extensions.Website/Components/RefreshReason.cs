namespace Zonit.Extensions.Website;

/// <summary>What changed when <c>ExtensionsBase.OnRefreshAsync</c> runs.</summary>
public enum RefreshReason
{
    /// <summary>The culture changed: texts re-render, data stays.</summary>
    Culture,

    /// <summary>The breadcrumbs changed: the component re-renders, data stays.</summary>
    Breadcrumbs,

    /// <summary>The selected organization changed.</summary>
    Workspace,

    /// <summary>The selected project changed.</summary>
    Catalog,

    /// <summary>The tenant or its settings changed.</summary>
    Tenant,

    /// <summary>The signed-in identity changed: sign-in, sign-out, or a new name, roles or permissions.</summary>
    Authentication,

    /// <summary>A configuration reload changed an <c>Options&lt;T&gt;()</c> value.</summary>
    Options,
}
