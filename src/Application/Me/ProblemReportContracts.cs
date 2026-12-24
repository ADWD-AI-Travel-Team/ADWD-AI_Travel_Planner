namespace AITravelPlanner.Application.Me;

public sealed record CreateProblemReportRequest(
    string? RunId,
    string? PlaceId,
    string? Reason,
    string? ScheduleId = null,
    string? Note = null);

public sealed record ProblemReportResponse(
    string ProblemReportId,
    string RunId,
    string PlaceId,
    string Reason,
    string? ScheduleId,
    string? Note,
    DateTimeOffset CreatedAt,
    string LogQueryFilter);

public sealed record ProblemReportListResponse(
    IReadOnlyList<ProblemReportResponse> Items);

public interface IProblemReportService
{
    Task<(ProblemReportResponse? Report, int FailureStatus)> CreateAsync(
        Guid accountId,
        CreateProblemReportRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ProblemReportResponse>> ListMineAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ProblemReportResponse>> ListAllAsync(
        int limit,
        CancellationToken cancellationToken);
}
