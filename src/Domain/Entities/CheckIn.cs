using Domain.Common;

namespace Domain.Entities;

public class CheckIn : BaseEntity
{
    public Guid AccountId { get; set; }
    public Guid PlaceId { get; set; }
    public DateTimeOffset CheckedInAt { get; set; }
    public DateOnly LocalDate { get; set; }

    public User User { get; set; } = null!;
    public Place Place { get; set; } = null!;
}
