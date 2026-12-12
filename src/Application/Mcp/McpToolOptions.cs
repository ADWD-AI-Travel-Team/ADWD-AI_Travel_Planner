namespace AITravelPlanner.Application.Mcp;

public sealed class McpToolOptions
{
    public const string SectionName = "MCP";
    public string? TravelTimeMatrixPath { get; set; }
    public string? WeatherDataPath { get; set; }
    public string? SecretKey { get; set; }
}
