using Application.Shared;
using AITravelPlanner.Application.DTOs;
using AITravelPlanner.Application.Me;

namespace AITravelPlanner.Application.Abstractions.Repositories;

public interface IMemberProfileRepository
{
    Task<MemberProfileDto?> GetProfileAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<MemberProfileDto?> ReplaceInterestsAsync(
        Guid accountId,
        IReadOnlyList<string> interests,
        CancellationToken cancellationToken);

    Task<AddWantToGoResult> AddWantToGoAsync(
        Guid accountId,
        string placeId,
        CancellationToken cancellationToken);

    Task<PagedList<WantToGoEntryDto>> GetWantToGoAsync(
        Guid accountId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken);

    Task<bool> RemoveWantToGoAsync(
        Guid accountId,
        string placeId,
        CancellationToken cancellationToken);
}
