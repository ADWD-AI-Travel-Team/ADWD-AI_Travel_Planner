namespace Domain.Shared;

public sealed record ValidationError(string Pointer, string Detail);
