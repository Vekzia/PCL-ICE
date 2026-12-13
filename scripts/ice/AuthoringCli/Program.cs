using System.Text.Json;
using PCL.Core.App.Configuration;
using PCL.Launcher.Authoring;
using PCL.Launcher.Contracts;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: AuthoringCli TEMPLATE DESTINATION [MODULE_IDS|all|none] [BUILD_ID] [PRESET_JSON]");
    return 2;
}
try
{
    var service = new AuthoringService(args[0], args.ElementAtOrDefault(3));
    var selection = args.ElementAtOrDefault(2) ?? "all";
    var modules = selection == "all" ? service.Template.Modules.Select(x => x.Id).ToArray()
        : selection is "none" or "minimal" ? [] : selection.Split(',', StringSplitOptions.RemoveEmptyEntries);
    var preset = args.ElementAtOrDefault(4) is { } path ? DistributionPreset.Read(path) : new DistributionPreset();
    var result = await service.ExportAsync(new AuthoringRequest { Destination = args[1], ModuleIds = modules, Preset = preset });
    Console.WriteLine(JsonSerializer.Serialize(new { result.Destination, result.FileCount, result.TotalBytes,
        result.Manifest.BuildId, result.Manifest.Rid, result.Manifest.RuntimeFlavor, modules = result.Manifest.Modules.Select(x => x.Id) }));
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
    return 1;
}
