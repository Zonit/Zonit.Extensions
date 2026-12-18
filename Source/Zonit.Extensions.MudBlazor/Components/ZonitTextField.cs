using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Utilities.Exceptions;
using System.Text.RegularExpressions;

namespace Zonit.Extensions.MudBlazor;

/// <summary>
/// MudTextField with automatic Value Object converter support.
/// Type T is inferred from @bind-Value - no need to specify T explicitly.
/// </summary>
/// <typeparam name="T">Inferred automatically from @bind-Value expression</typeparam>
/// <remarks>
/// <para>AOT and Trimming compatible - type resolution happens at compile time.</para>
/// <para><strong>Supported Value Objects:</strong> Title, Description, UrlSlug, Content, Url, Culture</para>
/// <para>
/// The converter catches all exceptions from Value Objects and displays user-friendly error messages.
/// When validation fails, the text is preserved in the input field (not cleared).
/// </para>
/// <para><strong>Counter=0:</strong> Automatically uses MaxLength from Value Object</para>
/// <para><strong>Copyable:</strong> Shows a copy-to-clipboard button on the right side</para>
/// </remarks>
/// <example>
/// <code>
/// &lt;ZonitTextField @bind-Value="Model.Title" Label="Title" /&gt;
/// &lt;ZonitTextField @bind-Value="Model.Title" Label="Title" Counter="0" /&gt;
/// &lt;ZonitTextField @bind-Value="Model.Title" Label="Title" Copyable /&gt;
/// </code>
/// </example>
public partial class ZonitTextField<T> : MudTextField<T>
{
    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;
    
    private int? _detectedMaxLength;
    private bool _isCopied;
    private CancellationTokenSource? _copyResetCts;
    private readonly bool _isUrlBoundField;
    
    /// <summary>
    /// When true, shows a copy-to-clipboard button on the right side of the input.
    /// Icon changes to green checkmark for 2 seconds after copying.
    /// </summary>
    [Parameter]
    public bool Copyable { get; set; }

    /// <summary>
    /// When true and the bound value is a <see cref="Url"/> (or nullable <c>Url?</c>),
    /// shows an "open in new tab" icon on the right side of the input. Clicking it
    /// asks the browser to open the current value in <c>target="_blank"</c>.
    /// </summary>
    /// <remarks>
    /// <para>The parameter is silently ignored for non-<see cref="Url"/> field types — it
    /// would be meaningless to "open" a <c>Title</c> or <c>Description</c>. Only an absolute
    /// <c>http</c> or <c>https</c> address is openable: while the field is empty, holds text the
    /// <see cref="Url"/> value object rejects, holds a relative path, or holds any other scheme
    /// (<c>javascript:</c>, <c>data:</c>, <c>file:</c>, …), the icon disables itself — it renders
    /// as a plain, non-clickable glyph and nothing is opened.</para>
    ///
    /// <para>When both <see cref="OpenNewTab"/> and <see cref="Copyable"/> are set,
    /// <see cref="OpenNewTab"/> wins (the URL icon is more action-specific). MudBlazor's
    /// <c>Adornment</c> slot only holds a single button, so consumers that need both
    /// behaviors on the same field should keep <see cref="Copyable"/> alone and reach
    /// for a separate copy control next to the input.</para>
    /// </remarks>
    [Parameter]
    public bool OpenNewTab { get; set; }

    public ZonitTextField()
    {
        var type = typeof(T);
        
        // Handle Nullable<T> - get underlying type
        var underlyingType = Nullable.GetUnderlyingType(type);
        var isNullable = underlyingType is not null;
        var targetType = underlyingType ?? type;

        _isUrlBoundField = targetType == typeof(Url);

        var converter = CreateConverterForType(targetType, isNullable);
        if (converter is not null)
        {
            Converter = converter;
        }
        
        // Auto-detect MaxLength from known Value Object types (AOT-friendly, no reflection)
        _detectedMaxLength = GetMaxLengthForType(targetType);
        if (_detectedMaxLength.HasValue)
        {
            // Allow 1 extra char so Value Object throws exception and user sees the error
            MaxLength = _detectedMaxLength.Value + 1;
        }
    }
    
    /// <summary>
    /// Returns MaxLength for known Value Object types. AOT/trimming compatible.
    /// </summary>
    private static int? GetMaxLengthForType(Type type)
    {
        if (type == typeof(Title))
            return Title.MaxLength;
        if (type == typeof(Description))
            return Description.MaxLength;
        
        // Other VOs don't have MaxLength constraints
        return null;
    }
    
    protected override void OnParametersSet()
    {
        base.OnParametersSet();

        // If Counter is 0 and we detected a MaxLength from VO, use it
        if (Counter == 0 && _detectedMaxLength.HasValue)
        {
            Counter = _detectedMaxLength.Value;
        }

        ApplyAdornment();
    }

    /// <summary>
    /// Refreshes the adornment state, then renders the underlying <c>MudTextField</c>.
    /// </summary>
    /// <param name="builder">The render tree builder supplied by the Blazor renderer.</param>
    /// <remarks>
    /// The adornment is recomputed here, not only in <see cref="OnParametersSet"/>, because
    /// OnParametersSet is one render behind the text it has to reflect: MudBlazor runs the
    /// ParameterState change handlers that refresh Text from Value *after* the base
    /// SetParametersAsync that raised OnParametersSet, and text edits originating inside the
    /// input re-render without raising OnParametersSet at all. Rendering is the only moment where
    /// the text shown to the user and the icon wired next to it are guaranteed to agree.
    /// </remarks>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ApplyAdornment();
        base.BuildRenderTree(builder);
    }

    /// <summary>
    /// Configures the single MudBlazor adornment slot from the current parameters and input text.
    /// </summary>
    private void ApplyAdornment()
    {
        // OpenNewTab takes precedence over Copyable because MudTextField's Adornment slot
        // can hold only one button. The check `_isUrlBoundField` keeps the parameter a
        // no-op for non-URL types (Title, Description, etc.) where opening a tab is
        // nonsense.
        if (OpenNewTab && _isUrlBoundField)
        {
            var target = ResolveOpenTabTarget();

            Adornment = Adornment.End;
            AdornmentIcon = Icons.Material.Filled.OpenInNew;
            AdornmentColor = global::MudBlazor.Color.Default;
            AdornmentAriaLabel = "Open in new tab";

            // MudInputAdornment renders a clickable MudIconButton only when the click callback
            // carries a delegate, and a plain, inert MudIcon otherwise — so dropping the callback
            // is how the icon "disables itself" for values that must never reach window.open.
            OnAdornmentClick = target is null
                ? default
                : EventCallback.Factory.Create<MouseEventArgs>(this, OpenInNewTabAsync);
        }
        else if (Copyable)
        {
            Adornment = Adornment.End;
            AdornmentIcon = _isCopied ? Icons.Material.Filled.Check : Icons.Material.Filled.ContentCopy;
            AdornmentColor = _isCopied ? global::MudBlazor.Color.Success : global::MudBlazor.Color.Default;
            AdornmentAriaLabel = _isCopied ? "Copied!" : "Copy to clipboard";
            OnAdornmentClick = EventCallback.Factory.Create<MouseEventArgs>(this, CopyToClipboardAsync);
        }
    }

    /// <summary>
    /// Returns the absolute http/https address the adornment would open for the text currently in
    /// the box, or <c>null</c> when that text must not be opened.
    /// </summary>
    private string? ResolveOpenTabTarget()
    {
        var text = ReadText;

        // ReadText is MudBaseInput's raw text state, not converter output: this class keeps the
        // rejected text visible while a conversion error is pending (see UpdateTextPropertyAsync),
        // so anything the user typed can show up here and must be re-validated every time.
        if (string.IsNullOrWhiteSpace(text))
            return null;

        // Parse through the same Url value object the field is bound to instead of hand-rolling —
        // what we open is then exactly what the model would have accepted.
        if (!Url.TryCreate(text, out var url))
            return null;

        // Url itself is deliberately permissive (Uri.TryCreate happily accepts "javascript:alert(1)",
        // "data:text/html,…" and "file:///c:/…" as valid absolute URIs), so the scheme allow-list is
        // this component's job: handing any of those to window.open would run attacker-authored
        // script or open a local file from the host page. Uri normalises the scheme to lower case.
        // Relative URLs have no scheme at all and are rejected too — the browser would resolve them
        // against the host app, which is not what an "open external link" affordance promises.
        return url.Scheme is "http" or "https" ? url.Value : null;
    }

    private async Task OpenInNewTabAsync(MouseEventArgs args)
    {
        // Re-validate on the click rather than trusting the state captured at render time: the
        // callback can outlive the text it was wired for, and the scheme check is a security
        // boundary, not a UI nicety.
        var target = ResolveOpenTabTarget();
        if (target is null)
            return;

        // window.open with noopener avoids tab-nabbing — the new tab cannot drive
        // window.opener back into the host page.
        try
        {
            await JsRuntime.InvokeVoidAsync("open", target, "_blank", "noopener,noreferrer");
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
        {
            // Popup blocked, circuit gone or call cancelled: nothing to recover, nothing to show.
        }
    }

    private async Task CopyToClipboardAsync(MouseEventArgs args)
    {
        var text = ReadText;
        if (!string.IsNullOrEmpty(text))
        {
            try
            {
                await JsRuntime.InvokeVoidAsync("mudWindow.copyToClipboard", text);
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Clipboard denied or circuit gone: do not claim "Copied!".
                return;
            }
            
            // Show "Copied!" feedback
            _isCopied = true;
            AdornmentIcon = Icons.Material.Filled.Check;
            AdornmentColor = global::MudBlazor.Color.Success;
            AdornmentAriaLabel = "Copied!";
            StateHasChanged();
            
            // Reset after 2 seconds
            _copyResetCts?.Cancel();
            _copyResetCts = new CancellationTokenSource();
            try
            {
                await Task.Delay(2000, _copyResetCts.Token);
                _isCopied = false;
                AdornmentIcon = Icons.Material.Filled.ContentCopy;
                AdornmentColor = global::MudBlazor.Color.Default;
                AdornmentAriaLabel = "Copy to clipboard";
                // No StateHasChanged here: the handler runs through an EventCallback bound to this
                // component, so Blazor re-renders when the task completes.
            }
            catch (TaskCanceledException)
            {
                // Ignore - user clicked again before timeout
            }
        }
    }
    
    /// <summary>
    /// Override to prevent Text from being cleared when there's a conversion error.
    /// When Value is null/default due to conversion failure, we don't want to update Text.
    /// </summary>
    protected override Task UpdateTextPropertyAsync(bool updateValue)
    {
        // Don't update Text if there's a conversion error - preserve user input
        if (ConversionError)
        {
            return Task.CompletedTask;
        }
        
        return base.UpdateTextPropertyAsync(updateValue);
    }
    
    private static IReversibleConverter<T?, string?>? CreateConverterForType(Type targetType, bool isNullable)
    {
        if (targetType == typeof(Title))
            return new ValueObjectConverter<T, Title>(
                v => v.Value,
                s => new Title(s),
                Title.Empty,
                isNullable);
                
        if (targetType == typeof(Description))
            return new ValueObjectConverter<T, Description>(
                v => v.Value,
                s => new Description(s),
                Description.Empty,
                isNullable);
                
        if (targetType == typeof(UrlSlug))
            return new ValueObjectConverter<T, UrlSlug>(
                v => v.Value,
                s => new UrlSlug(s),
                UrlSlug.Empty,
                isNullable);
                
        if (targetType == typeof(Content))
            return new ValueObjectConverter<T, Content>(
                v => v.Value,
                s => new Content(s),
                Content.Empty,
                isNullable);
                
        if (targetType == typeof(Url))
            return new ValueObjectConverter<T, Url>(
                v => v.Value,
                s => new Url(s),
                Url.Empty,
                isNullable);
                
        if (targetType == typeof(Extensions.Culture))
            return new ValueObjectConverter<T, Extensions.Culture>(
                v => v.Value,
                s => new Extensions.Culture(s),
                Extensions.Culture.Empty,
                isNullable);
                
        return null;
    }
}

/// <summary>
/// Converter for Value Objects using MudBlazor v9 IReversibleConverter API.
/// Catches all exceptions from Value Objects and displays user-friendly error messages.
/// Throws ConversionException on validation failure - MudBlazor automatically displays it.
/// </summary>
internal sealed partial class ValueObjectConverter<T, TValueObject> : IReversibleConverter<T?, string?>
    where TValueObject : struct
{
    private readonly Func<TValueObject, string> _getValue;
    private readonly Func<string, TValueObject> _createFromString;
    private readonly TValueObject _emptyValue;
    private readonly bool _isNullable;

    public ValueObjectConverter(
        Func<TValueObject, string> getValue,
        Func<string, TValueObject> createFromString,
        TValueObject emptyValue,
        bool isNullable)
    {
        _getValue = getValue;
        _createFromString = createFromString;
        _emptyValue = emptyValue;
        _isNullable = isNullable;
    }

    /// <summary>
    /// Converts Value Object to string for display (T → string).
    /// </summary>
    public string? Convert(T? value)
    {
        if (value is null)
            return string.Empty;
            
        if (value is TValueObject vo)
        {
            if (vo.Equals(_emptyValue))
                return string.Empty;
            return _getValue(vo);
        }

        return string.Empty;
    }

    /// <summary>
    /// Converts string back to Value Object (string → T).
    /// Throws ConversionException on validation failure - MudBlazor displays the error.
    /// </summary>
    public T? ConvertBack(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ConvertToT(_emptyValue);
        }

        try
        {
            var result = _createFromString(value);
            return ConvertToT(result);
        }
        catch (Exception ex)
        {
            // Extract user-friendly message (remove technical details)
            var errorMessage = CleanErrorMessage(ex.Message);
            
            // Throw ConversionException - MudBlazor v9 catches this and displays the error
            // The text in input is preserved by our UpdateTextPropertyAsync override
            throw new ConversionException(errorMessage, null, ex);
        }
    }
    
    /// <summary>
    /// Removes technical details from exception message.
    /// Removes: "(Parameter 'xxx')" suffix and "Current length: xxx." part
    /// Example: "Title cannot exceed 60 characters. Current length: 110. (Parameter 'value')"
    /// Becomes: "Title cannot exceed 60 characters."
    /// </summary>
    private static string CleanErrorMessage(string message)
    {
        // Remove "(Parameter 'xxx')" suffix
        var parameterIndex = message.LastIndexOf(" (Parameter '", StringComparison.Ordinal);
        if (parameterIndex > 0)
        {
            message = message[..parameterIndex];
        }
        
        // Remove "Current length: xxx." part using regex
        message = CurrentLengthPattern().Replace(message, "");
        
        return message.Trim();
    }
    
    [GeneratedRegex(@"\s*Current length:\s*\d+\.?", RegexOptions.IgnoreCase)]
    private static partial Regex CurrentLengthPattern();
    
    private T? ConvertToT(TValueObject value)
    {
        if (_isNullable)
        {
            // T is Nullable<TValueObject>
            return (T)(object)(TValueObject?)value;
        }
        else
        {
            // T is TValueObject
            return (T)(object)value;
        }
    }
}
