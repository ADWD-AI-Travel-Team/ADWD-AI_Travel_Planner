namespace Domain.Shared;

public sealed class ValidationResult : Result, IValidationResult
{
    private readonly ValidationError[] _errors;

    private ValidationResult(Error error, ValidationError[] errors)
        : base(error)
    {
        _errors = errors;
    }

    ValidationError[] IValidationResult.Errors => _errors;

    public static ValidationResult WithErrors(Error error, ValidationError[] errors) =>
        new(error, errors);
}

public sealed class ValidationResult<TValue> : Result<TValue>, IValidationResult
{
    private readonly ValidationError[] _errors;

    private ValidationResult(Error error, ValidationError[] errors)
        : base(default, error)
    {
        _errors = errors;
    }

    ValidationError[] IValidationResult.Errors => _errors;

    public static ValidationResult<TValue> WithErrors(Error error, ValidationError[] errors) =>
        new(error, errors);
}
