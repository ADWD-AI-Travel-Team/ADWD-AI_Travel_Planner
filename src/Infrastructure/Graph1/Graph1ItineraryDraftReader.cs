using System.Globalization;
using System.Text.Json;
using AITravelPlanner.Application.Graph1;
using Application.Abstractions.Storage;

namespace AITravelPlanner.Infrastructure.Graph1;

/// <summary>Reads Graph 2's private draft and enriches catalog IDs for the review UI.</summary>
public sealed class Graph1ItineraryDraftReader(IJsonAssetReader assets) : IGraph1ItineraryDraftReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<JsonElement?> ReadAsync(Guid runId, CancellationToken cancellationToken)
    {
        var runKey = runId.ToString("D", CultureInfo.InvariantCulture);
        var draft = await assets.ReadAsync($"{runKey}_drafting.json", cancellationToken);
        if (draft is null)
            return null;

        var confirmed = await assets.ReadAsync($"{runKey}_confirmed_places.json", cancellationToken)
            ?? throw new InvalidOperationException("The confirmed places asset is unavailable.");
        var group = await assets.ReadAsync($"{runKey}_group_context.json", cancellationToken)
            ?? throw new InvalidOperationException("The group context asset is unavailable.");

        EnsureRunId(draft.Value, runKey, "draft");
        EnsureRunId(confirmed, runKey, "confirmed places");
        EnsureRunId(group, runKey, "group context");

        var catalog = confirmed.GetProperty("candidates").EnumerateArray()
            .ToDictionary(ReadString("placeId"), StringComparer.Ordinal);
        var pinnedIds = confirmed.GetProperty("confirmation").GetProperty("pinnedPlaceIds")
            .EnumerateArray().Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal);

        var days = new List<object>();
        foreach (var day in draft.Value.GetProperty("draft").GetProperty("days").EnumerateArray())
        {
            var stops = new List<object>();
            foreach (var stop in day.GetProperty("stops").EnumerateArray())
            {
                var placeId = stop.GetProperty("placeId").GetString()
                    ?? throw new InvalidOperationException("A draft stop has no place ID.");
                if (!catalog.TryGetValue(placeId, out var place))
                    throw new InvalidOperationException("A draft stop does not match a confirmed place.");

                var catalogItems = place.GetProperty("items").EnumerateArray()
                    .ToDictionary(ReadString("itemId"), StringComparer.Ordinal);
                var items = new List<object>();
                long stopCost = 0;
                foreach (var allocation in stop.GetProperty("items").EnumerateArray())
                {
                    var itemId = allocation.GetProperty("itemId").GetString()
                        ?? throw new InvalidOperationException("A draft item has no item ID.");
                    if (!catalogItems.TryGetValue(itemId, out var catalogItem))
                        throw new InvalidOperationException("A draft item does not match a confirmed catalog item.");
                    var quantity = allocation.GetProperty("quantity").GetInt32();
                    var unitPrice = catalogItem.GetProperty("unitPriceVnd").GetInt64();
                    var totalPrice = checked(unitPrice * quantity);
                    stopCost = checked(stopCost + totalPrice);
                    items.Add(new
                    {
                        itemId,
                        name = catalogItem.GetProperty("displayName").GetString(),
                        travelerAlias = allocation.GetProperty("travelerAlias").GetString(),
                        quantity,
                        unitPriceVnd = unitPrice,
                        totalPriceVnd = totalPrice
                    });
                }

                stops.Add(new
                {
                    placeId,
                    name = place.GetProperty("name").GetString(),
                    category = place.GetProperty("category").GetString(),
                    district = place.GetProperty("district").GetString(),
                    startTime = stop.GetProperty("startTime").GetString(),
                    endTime = stop.GetProperty("endTime").GetString(),
                    pinned = pinnedIds.Contains(placeId),
                    costVnd = stopCost,
                    items
                });
            }
            days.Add(new { date = day.GetProperty("date").GetString(), stops });
        }

        var cost = draft.Value.GetProperty("costSummary");
        var validationResult = draft.Value.GetProperty("validationResult");
        var memberCaps = group.GetProperty("memberCaps");
        var caps = memberCaps.EnumerateObject().Select(item => item.Value.GetInt64()).ToArray();
        var violations = draft.Value.GetProperty("validationResult").GetProperty("violations")
            .EnumerateArray().Select(violation => new
            {
                rule = violation.TryGetProperty("rule", out var rule) ? rule.GetString() : null,
                title = violation.TryGetProperty("code", out var code) ? code.GetString() : "Validation issue",
                message = violation.TryGetProperty("message", out var message) ? message.GetString() : string.Empty
            }).ToArray();

        var response = new
        {
            runId = runKey,
            status = validationResult.GetProperty("valid").GetBoolean()
                ? "draft_ready"
                : "draft_with_issues",
            days,
            totals = new
            {
                groupTotalVnd = cost.GetProperty("groupTotalVnd").GetInt64(),
                groupBudgetVnd = group.GetProperty("groupBudgetVnd").GetInt64(),
                lowestCapVnd = caps.Length == 0 ? (long?)null : caps.Min(),
                members = cost.GetProperty("members").Clone()
            },
            validation = new
            {
                valid = validationResult.GetProperty("valid").GetBoolean(),
                issues = violations
            }
        };
        return JsonSerializer.SerializeToElement(response, JsonOptions);
    }

    private static Func<JsonElement, string> ReadString(string propertyName) => item =>
        item.GetProperty(propertyName).GetString()
        ?? throw new InvalidOperationException($"A catalog item has no {propertyName}.");

    private static void EnsureRunId(JsonElement document, string expected, string name)
    {
        if (!document.TryGetProperty("runId", out var runId)
            || !string.Equals(runId.GetString(), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The {name} asset does not belong to this run.");
    }
}
