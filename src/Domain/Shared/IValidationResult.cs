namespace Domain.Shared;

public interface IValidationResult
{
    ValidationError[] Errors { get; }
}
