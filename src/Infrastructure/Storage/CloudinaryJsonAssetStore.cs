using System.Text.Json;
using Application.Abstractions.Storage;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Options;

namespace AITravelPlanner.Infrastructure.Storage;

public sealed class CloudinaryJsonAssetStore(IOptions<CloudinaryOptions> options) : IJsonAssetStore
{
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
            Overwrite = true,
            Invalidate = true
        };
        var result = await cloudinary.UploadAsync(
            parameters, settings.DeliveryType, cancellationToken);
        if (result.Error is not null)
        {
            throw new InvalidOperationException(
                $"The Cloudinary upload failed: {result.Error.Message}");
        }
    }

    private static string FileName(string publicId)
        => publicId.EndsWith(".json", StringComparison.Ordinal) ? publicId : $"{publicId}.json";
}
