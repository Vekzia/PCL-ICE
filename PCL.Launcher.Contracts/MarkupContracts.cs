using Avalonia.Controls;

namespace PCL.Launcher.Contracts;

public sealed class MarkupRenderResult
{
    public List<Control> Controls { get; } = [];
    public List<string> UnsupportedEventTypes { get; } = [];
    public List<string> UnrecognizedEventTypes { get; } = [];
    public List<string> Warnings { get; } = [];
    public bool Success { get; init; }
    public string? Error { get; init; }
}

/// <summary>Shared optional markup service for homepage and help without feature-to-feature references.</summary>
public interface IMarkupRenderer
{
    string ReplaceArguments(string text);
    MarkupRenderResult RenderFragment(string? fragment, Func<string, object?> resolveResource);
    MarkupRenderResult RenderAvalonia(string? xaml);
}

public static class MarkupFeatures
{
    public static IMarkupRenderer? Current { get; set; }
    public static IMarkupRenderer Renderer => Current
        ?? throw new InvalidOperationException("The support.markup feature is not loaded.");
}
