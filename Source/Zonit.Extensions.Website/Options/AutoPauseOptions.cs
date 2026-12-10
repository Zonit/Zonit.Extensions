namespace Zonit.Extensions.Website;

/// <summary>
/// Per-Site switch for the .NET 11 automatic circuit pause
/// (<c>Microsoft.AspNetCore.Components.Server.AutoPause</c>), read once when the Site is mapped.
/// </summary>
/// <remarks>
/// <para>When <see cref="Enabled"/>, <c>UseWebsite</c> adds
/// <c>WithBrowserOptions(o =&gt; o.AddAutoPause(...))</c> to the Site's Razor components endpoint.
/// The settings reach the browser in the page's <c>Blazor-Configuration</c> comment, and the
/// package's JS initializer pauses the circuit once the tab has been hidden for
/// <see cref="HiddenDelay"/>. It waits while the circuit is busy, while a text field holds unsaved
/// input, while audio/video plays, during picture-in-picture and while a Web Lock is held.</para>
///
/// <para>A paused circuit's state is persisted and the circuit is released; showing the tab resumes
/// it. Components that keep state the framework cannot persist lose it on resume, which is why
/// this is opt-in.</para>
/// </remarks>
public sealed class AutoPauseOptions
{
    /// <summary>Pause hidden tabs' circuits. Default <see langword="false"/>.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// How long a tab must stay hidden before its circuit is paused. <see langword="null"/> keeps the
    /// framework default (two minutes). Must be greater than zero — the framework rejects anything
    /// else when the Site is mapped.
    /// </summary>
    public TimeSpan? HiddenDelay { get; set; }
}
