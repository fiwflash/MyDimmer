using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class ScopeItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public override string ToString() => Name;
}

public static class ScopeHelper
{
    public static List<ScopeItem> Build(AppSettings settings, IReadOnlyList<DisplayRuntime> activeDisplays, bool includeAll = true, string? ensureTargetId = null)
    {
        var items = new List<ScopeItem>();
        if (includeAll) items.Add(new ScopeItem { Id = Scopes.All, Name = "All displays" });
        foreach (var d in activeDisplays)
        {
            items.Add(new ScopeItem { Id = d.Id, Name = "Display: " + d.Label });
        }
        foreach (var g in settings.LinkedGroups)
        {
            int activeCount = g.DisplayIds.Count(id => activeDisplays.Any(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)));
            string suffix = activeCount > 0 ? "" : " (no active displays)";
            items.Add(new ScopeItem { Id = g.Id, Name = "Group: " + g.Name + suffix });
        }
        if (!string.IsNullOrEmpty(ensureTargetId) && items.All(i => i.Id != ensureTargetId))
        {
            string name = ensureTargetId == Scopes.All ? "All displays" : ensureTargetId + " (not connected)";
            items.Insert(0, new ScopeItem { Id = ensureTargetId, Name = name });
        }
        return items;
    }

    public static void Populate(ComboBox combo, IEnumerable<ScopeItem> items, string? selectedId)
    {
        combo.Items.Clear();
        int selected = 0;
        int index = 0;
        foreach (var item in items)
        {
            combo.Items.Add(item);
            if (selectedId != null && string.Equals(item.Id, selectedId, StringComparison.OrdinalIgnoreCase)) selected = index;
            index++;
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = selected;
    }

    public static string? SelectedId(ComboBox combo) => (combo.SelectedItem as ScopeItem)?.Id;
}
