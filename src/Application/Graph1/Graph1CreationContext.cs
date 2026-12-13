namespace AITravelPlanner.Application.Graph1;

public sealed record Graph1CreationContext(
    Guid GroupId,
    long TotalBudgetVnd,
    IReadOnlyList<Graph1MemberSnapshot> Members);

public sealed record Graph1MemberSnapshot(
    Guid AccountId,
    string TravelerAlias,
    long CapVnd,
    IReadOnlyList<string> Interests,
    IReadOnlyList<string> VisitedPlaceIds);
