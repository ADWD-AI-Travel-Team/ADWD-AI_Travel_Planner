namespace AITravelPlanner.Application.Graph1;

/// <summary>Publishes a confirmed Graph 1 run as the two Cloudinary assets Graph 2 reads.</summary>
public interface IPlacesConfirmedHandoff
{
    Task HandoffAsync(Guid runId, CancellationToken cancellationToken);
}
