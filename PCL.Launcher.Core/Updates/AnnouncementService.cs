using PCL.Core.App;
using PCL.Core.App.Branding;
using PCL.Core.App.Localization;
using PCL.Core.IO.Net;
using PCL.Core.Utils;

namespace PCL;

/// <summary>Only validated Ice announcements reach the UI; legacy CE payload/cache data is ignored.</summary>
public static class AnnouncementService
{
    public static void Load()
    {
        if (States.System.AnnounceSolution > 1) return;
        var target = IceOperationsContext.Target;
        var endpoints = EndpointCatalog.Current;
        var client = new IceOperationsClient(NetworkService.GetClient(), endpoints, Path.Combine(Paths.SharedLocalData, "Operations"));
        IceAnnouncementDocument document;
        try { document = client.GetAnnouncementsAsync(target).GetAwaiter().GetResult(); }
        catch (Exception ex)
        {
            LauncherCommon.Log(ex, "[Ice] Announcement source is unavailable; no other distribution source will be used.");
            return;
        }
        var sourceNamespace = endpoints.AnnouncementNamespace(target);
        var shown = States.ShowedAnnouncements.Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var pending = document.Announcements.Where(item => item.Matches(target.Flavor, target.Rid, DateTimeOffset.UtcNow)
            && !shown.Contains(item.ReceiptId(sourceNamespace))).ToList();
        LauncherCommon.RunInNewThread(() =>
        {
            foreach (var item in pending)
            {
                if (UpdateUi.Current is not { } ui) break;
                var language = LocalizationService.CurrentLanguage.Code;
                var buttons = item.GetAvailableActions(PCL.Core.Platform.ApplicationRuntime.GetService<IIceFeatureNavigator>());
                var first = buttons.ElementAtOrDefault(0);
                var second = buttons.ElementAtOrDefault(1);
                ui.ShowMessageBox(item.Body.Resolve(language), item.Title.Resolve(language), first?.Text.Resolve(language) ?? "",
                    second?.Text.Resolve(language) ?? "", Lang.Text("Common.Action.Close"),
                    button1Action: () => { if (first is not null) AnnouncementActions.Current?.Execute(first.Action); },
                    button2Action: () => { if (second is not null) AnnouncementActions.Current?.Execute(second.Action); });
                shown.Add(item.ReceiptId(sourceNamespace));
                States.ShowedAnnouncements = string.Join("|", shown);
            }
        }, "Ice Announcements");
    }
}
