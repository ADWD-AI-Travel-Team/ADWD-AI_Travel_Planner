namespace AITravelPlanner.Application.Groups;

public interface IGroupService
{
    Task<GroupOperationResult<GroupDetailDto>> CreateGroupAsync(
        Guid accountId,
        Guid sessionId,
        string? name,
        long totalBudgetVnd,
        GroupMutationContext mutation,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<GroupListDto>> GetGroupsAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<GroupDetailDto>> GetGroupAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<GroupDetailDto>> UpdateGroupTotalAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        long totalBudgetVnd,
        long expectedRevision,
        GroupMutationContext mutation,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<GroupDetailDto>> UpdateOwnCapAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        long? capVnd,
        long expectedRevision,
        GroupMutationContext mutation,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<InvitationPreviewDto>> PreviewInvitationAsync(
        string? token,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<InvitationCreatedDto>> CreateOrRotateInvitationAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        GroupMutationContext mutation,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<bool>> RevokeInvitationAsync(
        Guid accountId,
        Guid sessionId,
        Guid groupId,
        GroupMutationContext mutation,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<GroupDetailDto>> AcceptInvitationAsync(
        Guid accountId,
        Guid sessionId,
        string? token,
        GroupMutationContext mutation,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<Guid?>> GetActiveGroupAsync(
        Guid accountId,
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<GroupOperationResult<Guid?>> SetActiveGroupAsync(
        Guid accountId,
        Guid sessionId,
        Guid? groupId,
        GroupMutationContext mutation,
        CancellationToken cancellationToken);
}
