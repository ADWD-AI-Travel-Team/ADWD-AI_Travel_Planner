using Domain.Shared;

namespace AITravelPlanner.Application.Mcp;

public interface IMcpToolService
{
    Task<Result> RegisterAttemptAsync(Guid runId, CancellationToken cancellationToken);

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
