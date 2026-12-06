using Microsoft.AspNetCore.Identity;
using System.Text.Json;

namespace Domain.Entities;

public class User : IdentityUser<Guid>
{
    private static readonly JsonElement EmptyInterests = JsonDocument.Parse("[]").RootElement.Clone();

    public string DisplayName { get; set; } = string.Empty;
    public string Status { get; set; } = "active";
    public JsonElement Interests { get; set; } = EmptyInterests;
    public bool DiagnosticsAccess { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<Session> Sessions { get; set; } = new List<Session>();
    public ICollection<WantToGo> WantToGoPlaces { get; set; } = new List<WantToGo>();
    public ICollection<CheckIn> CheckIns { get; set; } = new List<CheckIn>();
    public ICollection<Review> Reviews { get; set; } = new List<Review>();
}
