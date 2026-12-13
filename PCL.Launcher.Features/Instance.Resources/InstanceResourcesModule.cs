using Microsoft.Extensions.DependencyInjection;
using PCL.Launcher.Contracts;
using PCL.Navigation;
using PCL.Views.Pages.Instance;
using static PCL.Navigation.PageDescriptorFactory;

namespace PCL.Launcher.Features.Instance.Resources;

/// <summary>Registers the independently installed instance.resources feature.</summary>
public sealed class InstanceResourcesModule : ILauncherFeatureModule
{
    public string Id => "instance.resources";
    public int ApiVersion => 1;

    public void RegisterServices(IServiceCollection services)
    {
    }

    public void ContributePages(IPageContributionRegistry pages)
    {
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionMod,
            "Instance.Left.Mod",
            "lucide/puzzle",
            "resources",
            6,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageInstanceCompResource>(sp, Comp.CompType.Mod),
            refresh: true));
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionModDisabled,
            "Instance.Left.Mod",
            "lucide/puzzle",
            "resources",
            7,
            (sp, _) => ActivatorUtilities.CreateInstance<PageInstanceModDisabled>(sp)));
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionResourcePack,
            "Instance.Left.ResourcePacks",
            "lucide/layers",
            "resources",
            8,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageInstanceCompResource>(
                    sp,
                    Comp.CompType.ResourcePack),
            refresh: true,
            logoScale: 0.85d));
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionShader,
            "Instance.Left.Shaders",
            "lucide/sparkles",
            "resources",
            9,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageInstanceCompResource>(
                    sp,
                    Comp.CompType.Shader),
            refresh: true,
            logoScale: 1.15d));
        pages.AddSubPage(Sub(
            PageIds.InstanceSetup,
            SubPageIds.VersionSchematic,
            "Instance.Left.Schematics",
            "lucide/file-box",
            "resources",
            10,
            (sp, _) =>
                ActivatorUtilities.CreateInstance<PageInstanceCompResource>(
                    sp,
                    Comp.CompType.Schematic),
            refresh: true,
            logoScale: 0.85d));
    }

    public void RegisterLifecycle(IFeatureLifecycleRegistry lifecycle) { }
}
