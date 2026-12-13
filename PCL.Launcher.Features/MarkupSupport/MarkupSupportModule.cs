using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.UI.Xaml;

namespace PCL.Launcher.Features.MarkupSupport;

public sealed class MarkupSupportModule : ILauncherFeatureModule
{
    public string Id => "support.markup";

    public void RegisterServices(IServiceCollection services)
    {
        var renderer = new MarkupRenderer();
        services.AddSingleton<IMarkupRenderer>(renderer);
        MarkupFeatures.Current = renderer;
    }

    private sealed class MarkupRenderer : IMarkupRenderer
    {
        public string ReplaceArguments(string text) => MarkupArguments.ReplaceArguments(text);

        public MarkupRenderResult RenderFragment(string? fragment, Func<string, object?> resolveResource)
        {
            var rendered = RuntimeXamlRenderer.RenderFragment(fragment, resolveResource);
            var result = new MarkupRenderResult { Success = rendered.Success, Error = rendered.Error };
            result.Controls.AddRange(rendered.Controls);
            result.Warnings.AddRange(rendered.Warnings);
            result.UnsupportedEventTypes.AddRange(rendered.UnsupportedEventTypes);
            result.UnrecognizedEventTypes.AddRange(rendered.UnrecognizedEventTypes);
            return result;
        }

        public MarkupRenderResult RenderAvalonia(string? xaml)
        {
            var rendered = HomepageAvaloniaRenderer.Render(xaml);
            var result = new MarkupRenderResult { Success = rendered.Root is not null && rendered.Error is null, Error = rendered.Error };
            if (rendered.Root is { } root) result.Controls.Add(root);
            result.Warnings.AddRange(rendered.Warnings);
            return result;
        }
    }
}
