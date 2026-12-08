namespace BCAS.Api.Models;

public class DashboardHighlight
{
    public string Label { get; set; } = string.Empty;
    public int Value { get; set; }

    /// <summary>The portal page where these can be dealt with.</summary>
    public string Link { get; set; } = string.Empty;
}
