using Domain.Common;

namespace Domain.Entities;

public class PlacePhoto : BaseEntity
{
    public Guid PlaceId { get; set; }
    public string Url { get; set; } = string.Empty;
    public string AltText { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string License { get; set; } = string.Empty;
    public string Attribution { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }

    public Place Place { get; set; } = null!;
}
