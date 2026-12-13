using PCL.Navigation;

namespace PCL.Launcher.Contracts;

/// <summary>Combines separately compiled child pages with roots supplied once by the shell.</summary>
public sealed class PageContributionRegistry : IPageContributionRegistry
{
    private readonly Dictionary<PageId, PageDescriptor> _roots = [];
    private readonly List<MainTabDescriptor> _tabs = [];
    private readonly List<SubPageDescriptor> _children = [];
    private readonly HashSet<PageId> _retainEmpty = [];

    public void AddRoot(PageDescriptor page, MainTabDescriptor? tab = null) => AddRoot(page, tab, page.SubPages.Count == 0 && page.DefaultSubPage is null);

    public void AddRoot(PageDescriptor page, MainTabDescriptor? tab, bool retainEmpty)
    {
        if (!_roots.TryAdd(page.Id, page)) throw new InvalidOperationException($"Duplicate page root: {page.Id}");
        if (tab is not null) _tabs.Add(tab);
        if (retainEmpty) _retainEmpty.Add(page.Id);
    }

    public void AddSubPage(SubPageDescriptor page) => _children.Add(page);

    public PageCatalogSnapshot Build()
    {
        foreach (var child in _children)
            if (!_roots.ContainsKey(child.Id.Parent)) throw new InvalidOperationException($"Missing page root: {child.Id.Parent}");
        var pages = _roots.Values.Select(root =>
        {
            var children = root.SubPages.Concat(_children.Where(child => child.Id.Parent == root.Id)).OrderBy(child => child.Order).ToArray();
            var defaultPage = children.Any(child => child.Id == root.DefaultSubPage) ? root.DefaultSubPage : children.Select(child => (SubPageId?)child.Id).FirstOrDefault();
            return root with { SubPages = children, DefaultSubPage = defaultPage };
        }).Where(page => page.SubPages.Count > 0 || _retainEmpty.Contains(page.Id)).ToArray();
        var ids = pages.Select(page => page.Id).ToHashSet();
        return PageCatalogBuilder.Build([new Contributions(pages, _tabs.Where(tab => ids.Contains(tab.DefaultPage)).ToArray())]);
    }

    private sealed record Contributions(IReadOnlyList<PageDescriptor> Pages, IReadOnlyList<MainTabDescriptor> MainTabs) : IPageModule;
}
