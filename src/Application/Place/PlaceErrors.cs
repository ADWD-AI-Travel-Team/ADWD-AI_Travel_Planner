using Domain.Shared;

namespace AITravelPlanner.Application.Place;

internal static class PlaceErrors
{
    public static readonly Error Internal = new(
        "https://ai-travel.example/problems/internal",
        "An unexpected error occurred.",
        "Internal error");

    public static readonly Error NotFound = new(
        "https://ai-travel.example/problems/not-found",
        "The place is not available in the catalog.",
        "Not found");

    public static readonly Error Forbidden = new(
        "https://ai-travel.example/problems/forbidden",
        "A check-in at this place is required before submitting a review.",
        "Forbidden");

    public static readonly Error InvalidPagination = new(
        "https://ai-travel.example/problems/invalid-pagination",
        "The page or page size is invalid.",
        "Invalid pagination");
}
