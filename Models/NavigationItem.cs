namespace CodeMap.Models;

public sealed class NavigationItem
{
    public NavigationItem(string title, string icon, string description, string guidance, bool isDashboard = false)
    {
        Title = title;
        Icon = icon;
        Description = description;
        Guidance = guidance;
        IsDashboard = isDashboard;
    }

    public string Title { get; }

    public string Icon { get; }

    public string Description { get; }

    public string Guidance { get; }

    public bool IsDashboard { get; }
}
