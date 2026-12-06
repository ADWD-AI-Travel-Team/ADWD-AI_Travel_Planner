using Domain.Common;

namespace Domain.Entities;

public class WantToGo : BaseEntity
{
    public Guid AccountId { get; set; }
    public Guid PlaceId { get; set; }
    public DateTimeOffset SavedAt { get; set; }

    public User User { get; set; } = null!;
    public Place Place { get; set; } = null!;
}
