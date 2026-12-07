using Domain.Shared;

namespace AITravelPlanner.Application.Me;

internal static class Errors
{
    public static readonly Error Internal = new(
        "https://ai-travel.example/problems/internal",
        "An unexpected error occurred.",
        "Internal error");

    public static readonly Error NotFound = new(
        "https://ai-travel.example/problems/not-found",
        "The place is not available or is not in your list.",
        "Not found");

    public static readonly Error Conflict = new(
        "https://ai-travel.example/problems/conflict",
        "The place is already in your want-to-go list.",
        "Conflict");

}
