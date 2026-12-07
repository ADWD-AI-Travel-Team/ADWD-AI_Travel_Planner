using Application.Abstractions.Messaging;
using AITravelPlanner.Application.DTOs;

namespace AITravelPlanner.Application.Me;

public sealed record GetMemberProfileQuery(Guid AccountId) : IQuery<MemberProfileDto>;
