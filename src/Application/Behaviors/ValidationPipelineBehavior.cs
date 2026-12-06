using System.Text;
using Application.Abstractions.Messaging;
using Domain.Shared;
using FluentValidation;
using MediatR;

namespace Application.Behaviors;

public sealed class ValidationPipelineBehavior<TRequest, TResponse>
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull, IRequest<TResponse>
    where TResponse : Result
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public ValidationPipelineBehavior(IEnumerable<IValidator<TRequest>> validators)
    {
        _validators = validators;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var validationErrors = new List<ValidationError>();

        foreach (var validator in _validators)
        {
            var validationResult = await validator.ValidateAsync(request, cancellationToken);
            validationErrors.AddRange(validationResult.Errors.Select(failure =>
                new ValidationError(ToJsonPointer(failure.PropertyName), failure.ErrorMessage)));
        }

        var errors = validationErrors.Distinct().ToArray();
        if (errors.Length > 0)
        {
            return CreateValidationResult<TResponse>(errors);
        }

        return await next();
    }

    private static TResult CreateValidationResult<TResult>(ValidationError[] errors)
        where TResult : Result
    {
        var error = new Error(
            "about:blank",
            errors.Length == 1
                ? "The request contains one validation error."
                : $"The request contains {errors.Length} validation errors.");

        if (typeof(TResult) == typeof(Result))
        {
            return (TResult)(object)ValidationResult.WithErrors(error, errors);
        }

        if (!typeof(TResult).IsGenericType
            || typeof(TResult).GetGenericTypeDefinition() != typeof(Result<>))
        {
            throw new InvalidOperationException(
                $"Validation results are not supported for response type '{typeof(TResult)}'.");
        }

        var validationResultType = typeof(ValidationResult<>)
            .MakeGenericType(typeof(TResult).GenericTypeArguments[0]);
        var factory = validationResultType.GetMethod(nameof(ValidationResult<object>.WithErrors))
            ?? throw new InvalidOperationException(
                $"Could not find a validation result factory for response type '{typeof(TResult)}'.");
        var validationResult = factory.Invoke(null, new object?[] { error, errors })
            ?? throw new InvalidOperationException(
                $"Could not create a validation result for response type '{typeof(TResult)}'.");

        return (TResult)validationResult;
    }

    private static string ToJsonPointer(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            return string.Empty;
        }

        var segments = new List<string>();
        var currentSegment = new StringBuilder();

        void AddCurrentSegment()
        {
            if (currentSegment.Length == 0)
            {
                return;
            }

            segments.Add(currentSegment.ToString());
            currentSegment.Clear();
        }

        for (var index = 0; index < propertyName.Length; index++)
        {
            var character = propertyName[index];
            if (character == '.')
            {
                AddCurrentSegment();
            }
            else if (character == '[')
            {
                AddCurrentSegment();
                var closingBracket = propertyName.IndexOf(']', index + 1);
                if (closingBracket < 0)
                {
                    currentSegment.Append(character);
                    continue;
                }

                segments.Add(propertyName[(index + 1)..closingBracket]);
                index = closingBracket;
            }
            else if (character != ']')
            {
                currentSegment.Append(character);
            }
        }

        AddCurrentSegment();

        return string.Concat("/", string.Join("/", segments.Select(segment =>
            segment.Replace("~", "~0", StringComparison.Ordinal)
                .Replace("/", "~1", StringComparison.Ordinal))));
    }
}
