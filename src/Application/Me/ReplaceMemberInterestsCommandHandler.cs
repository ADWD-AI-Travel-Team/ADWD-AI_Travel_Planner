using Application.Abstractions.Messaging;
using AITravelPlanner.Application.Abstractions.Repositories;
using AITravelPlanner.Application.DTOs;
using Domain.Shared;

namespace AITravelPlanner.Application.Me;

public sealed class ReplaceMemberInterestsCommandHandler(IMemberProfileRepository repository)
    : ICommandHandler<ReplaceMemberInterestsCommand, MemberProfileDto>
{
    public async Task<Result<MemberProfileDto>> Handle(
        ReplaceMemberInterestsCommand request,
        CancellationToken cancellationToken)
    {
        var interests = request.Interests!
            .Select(interest => interest!.Trim())
            .ToArray();
        var profile = await repository.ReplaceInterestsAsync(
            request.AccountId,
            interests,
            cancellationToken);
        return profile is null
            ? Result.Failure<MemberProfileDto>(Errors.Internal)
            : Result.Success(profile);
    }
}
