using Domain.Common;

namespace Domain.Entities;

public class MenuItem : BaseEntity
{
    public string SourceItemId { get; set; } = string.Empty;
    public Guid PlaceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public long PriceVnd { get; set; }

    public Place Place { get; set; } = null!;
}
