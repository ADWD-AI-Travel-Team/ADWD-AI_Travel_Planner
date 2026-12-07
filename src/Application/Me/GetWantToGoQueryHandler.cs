using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using Application.Shared;
using Domain.Shared;

namespace AITravelPlanner.Application.Me;

public sealed class GetWantToGoQueryHandler(IMemberProfileRepository repository)
    : IQueryHandler<GetWantToGoQuery, PagedList<WantToGoEntryDto>>
{
    public async Task<Result<PagedList<WantToGoEntryDto>>> Handle(
        GetWantToGoQuery request,
        CancellationToken cancellationToken)
    {
        var page = await repository.GetWantToGoAsync(
            request.AccountId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);
        return Result.Success(page);
    }
}
