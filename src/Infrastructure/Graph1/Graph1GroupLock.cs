using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AITravelPlanner.Infrastructure.Graph1;

internal static class Graph1GroupLock
{
    public static async Task<bool> AcquireAsync(
        AppDbContext dbContext,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var groups = await dbContext.Groups
            .FromSqlInterpolated($"SELECT * FROM groups WHERE group_id = {groupId} FOR UPDATE")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        if (groups.Length == 0)
            return false;

        await dbContext.GroupMemberships
            .FromSqlInterpolated($"SELECT * FROM group_memberships WHERE group_id = {groupId} FOR UPDATE")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        return true;
    }
}
