using Microsoft.AspNetCore.Components;

namespace Starlight.Launcher.UI.Native.Kit;

/// <summary>Base of the components drawn by the launcher itself.</summary>
public abstract class SlComponent : ComponentBase
{
    [Parameter] public string? Class { get; set; }

    [Parameter] public string? Style { get; set; }

    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Attributes { get; set; }

    /// <summary>Joins class names, skipping the empty ones, and adds the ones given by the user.</summary>
    protected string Classes(params ReadOnlySpan<string?> names)
        => string.Join(' ', [.. names.ToArray().Append(Class).Where(n => !string.IsNullOrEmpty(n))]);
}

/// <summary>Base of the components that only wrap other content.</summary>
public abstract class SlContainerComponent : SlComponent
{
    [Parameter] public RenderFragment? ChildContent { get; set; }
}
