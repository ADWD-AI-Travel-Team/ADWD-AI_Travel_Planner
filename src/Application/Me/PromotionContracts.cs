namespace AITravelPlanner.Application.Me;

public sealed record CreatePromotionRequest(string? Title, string? Text, string? PlaceId);
public sealed record PromotionDecisionRequest(string? Decision, string? Reason);
public sealed record PromotionResponse(string PromotionId, string Kind, string Title, string Text, string? PlaceId, string Status, DateTimeOffset SubmittedAt, DateTimeOffset? WithdrawnAt);
public sealed record PromotionQueueResponse(IReadOnlyList<PromotionResponse> Items, string? NextCursor);

public interface IPromotions
{
    Task<(PromotionResponse? Promotion, int FailureStatus)> CreateAsync(Guid accountId, CreatePromotionRequest request, CancellationToken cancellationToken);
    Task<PromotionResponse?> GetAsync(Guid accountId, Guid postId, bool administrator, CancellationToken cancellationToken);
    Task<IReadOnlyList<PromotionResponse>> ListMineAsync(Guid accountId, string? status, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<PromotionResponse>> ListAsync(string? status, int limit, CancellationToken cancellationToken);
    Task<(PromotionResponse? Promotion, int FailureStatus)> DecideAsync(Guid adminAccountId, Guid postId, PromotionDecisionRequest request, CancellationToken cancellationToken);
    Task<int> WithdrawAsync(Guid accountId, Guid postId, CancellationToken cancellationToken);
}
