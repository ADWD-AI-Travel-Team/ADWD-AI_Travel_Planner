using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AITravelPlanner.Application.Me;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AITravelPlanner.Infrastructure.Social;

public sealed class OpenAiCompanionMatchScorer(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<OpenAiCompanionMatchScorer> logger) : ICompanionMatchScorer
{
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    public async Task<IReadOnlyList<MatchScoreResult>?> ScoreAsync(
        IReadOnlyList<MatchScoreCandidate> candidates,
        CancellationToken cancellationToken)
    {
        if (candidates.Count == 0)
            return [];

        if (candidates.Count > 20)
            return null;

        var apiKey = configuration["AI:ApiKey"]
            ?? configuration["OPENAI_API_KEY"]
            ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning("Companion match scoring unavailable: AI API key is not configured.");
            return null;
        }

        var model = configuration["AI:Model"];
        if (string.IsNullOrWhiteSpace(model))
            model = "gpt-4.1-mini";

        var endpoint = configuration["AI:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
            endpoint = "https://api.openai.com/v1/chat/completions";

        // Strict privacy boundary: only request-local indices and interest arrays.
        var inputPayload = new
        {
            candidates = candidates.Select(c => new
            {
                candidateIndex = c.CandidateIndex,
                requesterInterests = c.RequesterInterests,
                candidateInterests = c.CandidateInterests
            })
        };

        var requestBody = new
        {
            model,
            temperature = 0,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new
                {
                    role = "system",
                    content = "Score travel-interest overlap for each candidate pair from 0 to 100 (integer). Return ONLY valid JSON matching {\"scores\":[{\"candidateIndex\":0,\"matchScore\":72}]} with exactly one entry per input candidateIndex and no extra fields or prose."
                },
                new
                {
                    role = "user",
                    content = JsonSerializer.Serialize(inputPayload)
                }
            }
        };

        var stopwatch = Stopwatch.StartNew();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));

        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            httpRequest.Content = new StringContent(
                JsonSerializer.Serialize(requestBody),
                Encoding.UTF8,
                "application/json");

            using var response = await httpClient.SendAsync(httpRequest, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Companion match scoring failed with HTTP status {StatusCode} after {ElapsedMs}ms for {CandidateCount} candidates (model {Model}).",
                    (int)response.StatusCode,
                    stopwatch.ElapsedMilliseconds,
                    candidates.Count,
                    model);
                return null;
            }

            var rawResponse = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var outerDoc = JsonDocument.Parse(rawResponse);
            var content = outerDoc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();

            var validated = ValidateModelOutput(content, candidates.Select(c => c.CandidateIndex).ToHashSet());
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Companion match scoring completed (valid={Valid}, candidateCount={CandidateCount}, elapsedMs={ElapsedMs}, model={Model}).",
                    validated is not null,
                    candidates.Count,
                    stopwatch.ElapsedMilliseconds,
                    model);
            }
            return validated;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "Companion match scoring timed out after {ElapsedMs}ms for {CandidateCount} candidates.",
                stopwatch.ElapsedMilliseconds,
                candidates.Count);
            return null;
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Companion match scoring encountered an unexpected failure after {ElapsedMs}ms for {CandidateCount} candidates.",
                stopwatch.ElapsedMilliseconds,
                candidates.Count);
            return null;
        }
    }

    public static IReadOnlyList<MatchScoreResult>? ValidateModelOutput(
        string? jsonContent,
        IReadOnlySet<int> expectedIndices)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            var topProps = doc.RootElement.EnumerateObject().ToList();
            if (topProps.Count != 1 || topProps[0].Name != "scores" || topProps[0].Value.ValueKind != JsonValueKind.Array)
                return null;

            var scores = new List<MatchScoreResult>(expectedIndices.Count);
            var seen = new HashSet<int>();

            foreach (var item in topProps[0].Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    return null;

                var props = item.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
                if (props.Count != 2
                    || !props.TryGetValue("candidateIndex", out var idxElement)
                    || !props.TryGetValue("matchScore", out var scoreElement))
                    return null;

                if (idxElement.ValueKind != JsonValueKind.Number || !idxElement.TryGetInt32(out var idx))
                    return null;
                if (scoreElement.ValueKind != JsonValueKind.Number || !scoreElement.TryGetInt32(out var score))
                    return null;
                if (score is < 0 or > 100)
                    return null;
                if (!expectedIndices.Contains(idx) || !seen.Add(idx))
                    return null;

                scores.Add(new MatchScoreResult(idx, score));
            }

            if (seen.Count != expectedIndices.Count)
                return null;

            return scores;
        }
        catch
        {
            return null;
        }
    }
}
