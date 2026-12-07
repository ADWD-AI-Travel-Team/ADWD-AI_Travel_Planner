using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using Domain.Shared;

namespace AITravelPlanner.Application.Me;

public sealed class GetMemberProfileQueryHandler(IMemberProfileRepository repository)
    : IQueryHandler<GetMemberProfileQuery, MemberProfileDto>
{
    public async Task<Result<MemberProfileDto>> Handle(
        GetMemberProfileQuery request,
        CancellationToken cancellationToken)
    {
        var profile = await repository.GetProfileAsync(request.AccountId, cancellationToken);
        return profile is null
            ? Result.Failure<MemberProfileDto>(Errors.Internal)
            : Result.Success(profile);
    }
}
