namespace AITravelPlanner.Application.Schedules;

public static class ScheduleSizeLimits
{
    public static bool AllowsDayCount(int count) => count is >= 1 and <= 7;

    public static bool AllowsStopCount(int count) => count is >= 1 and <= 12;

    public static bool Allows(IReadOnlyList<SaveDay> days)
        => AllowsDayCount(days.Count) && days.All(day => AllowsStopCount(day.Stops.Count));
}
