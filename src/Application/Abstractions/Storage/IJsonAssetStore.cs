using System.Text.Json;

namespace Application.Abstractions.Storage;

/// <summary>Stores JSON documents under stable public identifiers.</summary>
public interface IJsonAssetStore
{
    Task UploadAsync(string publicId, JsonElement payload, CancellationToken cancellationToken);
}
