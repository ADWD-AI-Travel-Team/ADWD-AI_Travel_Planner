using Domain.Common;

namespace Domain.Entities;

public class Review : BaseEntity
{
    public Guid AccountId { get; set; }
    public Guid PlaceId { get; set; }
    public short Rating { get; set; }
    public int Revision { get; set; }

    public User User { get; set; } = null!;
    public Place Place { get; set; } = null!;
}
