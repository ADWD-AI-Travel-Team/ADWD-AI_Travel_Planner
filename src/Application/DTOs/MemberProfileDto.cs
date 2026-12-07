namespace AITravelPlanner.Application.DTOs;

public sealed record MemberProfileDto(
    string DisplayName,
    IReadOnlyList<string> Interests);
