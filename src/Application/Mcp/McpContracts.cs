namespace AITravelPlanner.Application.Mcp;

public sealed record McpTravelRequest(IReadOnlyList<string> FromPlaceIds, IReadOnlyList<string> ToPlaceIds);
public sealed record McpTravelResult(IReadOnlyList<McpTravelDuration> Durations);
public sealed record McpTravelDuration(string FromPlaceId, string ToPlaceId, int DurationMinutes);

public sealed record McpWeatherRequest(string StartDate, string EndDate);
public sealed record McpWeatherResult(IReadOnlyList<McpWeatherDay> Days, IReadOnlyList<McpPublicHoliday> PublicHolidays);
public sealed record McpWeatherDay(string Date, IReadOnlyList<int> RainProbabilityPercent);
public sealed record McpPublicHoliday(string Date, string Name);

public sealed record McpScheduleDay(
    string Date,
    IReadOnlyList<McpScheduleStop> Stops);

public sealed record McpScheduleStop(
    string PlaceId,
    string StartTime,
    string EndTime,
    IReadOnlyList<McpScheduleItem> Items);

public sealed record McpScheduleItem(
    string TravelerAlias,
    string ItemId,
    int Quantity);

public sealed record McpCostResult(
    long GroupTotalVnd,
    IReadOnlyList<McpMemberCost> Members);

public sealed record McpMemberCost(
    string TravelerAlias,
    long TotalVnd);

public sealed record McpValidationResult(bool Valid, IReadOnlyList<McpViolation> Violations);
public sealed record McpViolation(string Rule, string Code, string Message);
