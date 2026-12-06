using System.Text.Json;
using Domain.Common;

namespace Domain.Entities;

public class Place : BaseEntity
{
    public string SourcePlaceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryLabel { get; set; } = string.Empty;
    public string DistrictName { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public string CoordinatePrecision { get; set; } = string.Empty;
    public short? PriceLevel { get; set; }
    public long? TicketPriceVnd { get; set; }
    public string? IndoorOutdoor { get; set; }
    public int? TypicalDurationMin { get; set; }
    public JsonElement? OpeningHours { get; set; }
    public string? OpeningHoursNote { get; set; }
    public string[] Interests { get; set; } = Array.Empty<string>();
    public JsonElement Sources { get; set; }
    public string PublicationState { get; set; } = string.Empty;
    public bool PlanningRestricted { get; set; }
    public string MenuDataState { get; set; } = string.Empty;

    public ICollection<MenuItem> MenuItems { get; set; } = new List<MenuItem>();
    public ICollection<PlacePhoto> Photos { get; set; } = new List<PlacePhoto>();
}
