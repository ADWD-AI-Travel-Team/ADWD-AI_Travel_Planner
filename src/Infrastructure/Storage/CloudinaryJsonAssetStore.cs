using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Application.Abstractions.Storage;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.Infrastructure.Storage;

public sealed partial class CloudinaryJsonAssetStore(
    IOptions<CloudinaryOptions> options,
    IHttpClientFactory httpClientFactory) : IJsonAssetStore, IJsonAssetReader
{
    private const string HttpClientName = "CloudinaryJsonAssetReader";

    public async Task UploadAsync(
        string publicId,
        JsonElement payload,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicId);
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.CloudName)
            || string.IsNullOrWhiteSpace(settings.ApiKey)
            || string.IsNullOrWhiteSpace(settings.ApiSecret))
        {
            throw new InvalidOperationException("The Cloudinary configuration is incomplete.");
        }

        var cloudinary = new Cloudinary(
            new Account(settings.CloudName, settings.ApiKey, settings.ApiSecret));
        using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(payload));
        var parameters = new RawUploadParams
        {
            File = new FileDescription(FileName(publicId), stream),
            PublicId = publicId,
            Type = settings.DeliveryType,
            Overwrite = true,
            Invalidate = true
        };
        var result = await cloudinary.UploadAsync(
            parameters, "raw", cancellationToken);
        if (result.Error is not null)
        {
            throw new InvalidOperationException(
                $"The Cloudinary upload failed: {result.Error.Message}");
        }
    }

    public async Task<JsonElement?> ReadAsync(
        string publicId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicId);
        if (!PublicIdRegex().IsMatch(publicId))
            throw new ArgumentException("The Cloudinary JSON public ID is invalid.", nameof(publicId));

        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.CloudName)
            || string.IsNullOrWhiteSpace(settings.ApiKey)
            || string.IsNullOrWhiteSpace(settings.ApiSecret))
        {
            throw new InvalidOperationException("The Cloudinary configuration is incomplete.");
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var expiresAt = timestamp + 60;
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["expires_at"] = expiresAt.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["format"] = "json",
            ["public_id"] = publicId,
            ["timestamp"] = timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["type"] = settings.DeliveryType
        };
        var signingText = string.Join("&", parameters.Select(item => $"{item.Key}={item.Value}"));
        var signatureBytes = SHA1.HashData(Encoding.UTF8.GetBytes(signingText + settings.ApiSecret));
        var signature = Convert.ToHexStringLower(signatureBytes);
        var query = new Dictionary<string, string>
        {
            ["timestamp"] = parameters["timestamp"],
            ["public_id"] = publicId,
            ["format"] = "json",
            ["type"] = settings.DeliveryType,
            ["expires_at"] = parameters["expires_at"],
            ["signature"] = signature,
            ["api_key"] = settings.ApiKey
        };
        var queryString = string.Join("&", query.Select(item =>
            $"{Uri.EscapeDataString(item.Key)}={Uri.EscapeDataString(item.Value)}"));
        var url = $"https://api.cloudinary.com/v1_1/{Uri.EscapeDataString(settings.CloudName)}/raw/download?{queryString}";
        using var response = await httpClientFactory.CreateClient(HttpClientName)
            .GetAsync(url, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Cloudinary JSON download failed with HTTP {(int)response.StatusCode}.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Cloudinary JSON asset must contain an object.");
        return document.RootElement.Clone();
    }

    private static string FileName(string publicId)
        => publicId.EndsWith(".json", StringComparison.Ordinal) ? publicId : $"{publicId}.json";

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,128}\.json\z", RegexOptions.CultureInvariant)]
    private static partial Regex PublicIdRegex();
}
