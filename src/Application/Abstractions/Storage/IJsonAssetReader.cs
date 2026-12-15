using System.Text.Json;

namespace Application.Abstractions.Storage;

/// <summary>Reads private JSON documents by their stable asset identifiers.</summary>
public interface IJsonAssetReader
{
    Task<JsonElement?> ReadAsync(string publicId, CancellationToken cancellationToken);
}
