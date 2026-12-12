using Domain.Shared;

namespace AITravelPlanner.Application.Mcp;

public interface IMcpToolService
{
    Task<Result> RegisterAttemptAsync(Guid runId, CancellationToken cancellationToken);

    Task<Result<McpProfileResult>> GetProfileAsync(
        Guid runId,
        string member,
        CancellationToken cancellationToken);

    Task<Result<McpPlaceSearchResult>> SearchPlacesAsync(
        Guid runId,
        McpPlaceSearchRequest request,
        CancellationToken cancellationToken);

    Task<Result<McpMenuResult>> GetMenuAsync(
        Guid runId,
        string place,
        CancellationToken cancellationToken);

    Task<Result<McpTravelResult>> GetTravelTimeAsync(
        Guid runId,
        McpTravelRequest request,
        CancellationToken cancellationToken);

    Task<Result<McpWeatherResult>> GetWeatherAsync(
        Guid runId,
        McpWeatherRequest request,
        CancellationToken cancellationToken);

    Task<Result<McpCostResult>> ComputeCostAsync(
        Guid runId,
        IReadOnlyList<McpScheduleDay> days,
        CancellationToken cancellationToken);

    Task<Result<McpValidationResult>> ValidatePlanAsync(
        Guid runId,
        IReadOnlyList<McpScheduleDay> days,
        CancellationToken cancellationToken);
}
