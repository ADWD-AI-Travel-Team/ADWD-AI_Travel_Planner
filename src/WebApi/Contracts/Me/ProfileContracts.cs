namespace AITravelPlanner.WebApi.Contracts.Me;

/// <summary>Profile information for the authenticated member.</summary>
public sealed record ProfileResponse(
    string DisplayName,
    IReadOnlyList<string> Interests);

/// <summary>Payload for replacing the authenticated member's ordered interests.</summary>
public sealed record ReplaceProfileInterestsRequest
{
    public string[]? Interests { get; init; }
}

/// <summary>Payload for adding an eligible place to the authenticated member's list.</summary>
public sealed record AddWantToGoRequest
{
    public required string? PlaceId { get; init; }
}

/// <summary>A place saved to the authenticated member's want-to-go list.</summary>
public sealed record WantToGoEntryResponse(
    string PlaceId,
    string Name,
    string District,
    string Category,
    DateTimeOffset SavedAt);
