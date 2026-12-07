namespace AITravelPlanner.Application.Place;

public static class PlaceIdRules
{
    public static bool IsValid(string? placeId)
        => placeId is { Length: > 0 and <= 128 }
            && placeId.All(character =>
                char.IsAsciiLetterOrDigit(character)
                || character is '-' or '.' or '_' or '~' or ':');
}
