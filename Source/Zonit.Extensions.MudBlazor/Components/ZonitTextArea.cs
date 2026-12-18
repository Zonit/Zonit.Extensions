namespace Zonit.Extensions.MudBlazor;

/// <summary>
/// Multiline text input with automatic Value Object converter support.
/// Type T is inferred from @bind-Value - no need to specify T explicitly.
/// </summary>
/// <typeparam name="T">Inferred automatically from @bind-Value expression</typeparam>
/// <remarks>
/// <para>Wrapper around <see cref="ZonitTextField{T}"/> with Lines="3" by default.</para>
/// <para>AOT and Trimming compatible - type resolution happens at compile time.</para>
/// </remarks>
/// <example>
/// <code>
/// &lt;ZonitTextArea @bind-Value="Model.Description" Label="Description" /&gt;
/// &lt;ZonitTextArea @bind-Value="Model.Content" Label="Content" Lines="10" /&gt;
/// </code>
/// </example>
public class ZonitTextArea<T> : ZonitTextField<T>
{
    /// <summary>
    /// Three lines unless <c>Lines</c> is passed: the default is set before the parameters are applied,
    /// so an explicit <c>Lines="1"</c> is kept (it used to be overwritten with 3).
    /// </summary>
    public override Task SetParametersAsync(Microsoft.AspNetCore.Components.ParameterView parameters)
    {
        if (!parameters.TryGetValue<int>(nameof(Lines), out _))
            Lines = 3;

        return base.SetParametersAsync(parameters);
    }
}
