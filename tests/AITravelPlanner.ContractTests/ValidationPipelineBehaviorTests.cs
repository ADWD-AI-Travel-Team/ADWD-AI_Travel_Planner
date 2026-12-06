using AITravelPlanner.Application;
using Application.Abstractions.Messaging;
using Domain.Shared;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace AITravelPlanner.ContractTests;

public sealed class ValidationPipelineBehaviorTests
{
    [Fact]
    public async Task Validation_failure_short_circuits_mediatr_and_returns_json_pointer_errors()
    {
        var services = new ServiceCollection();
        services.AddApplicationDependencies();
        services.AddTransient<IValidator<TestCommand>, TestCommandValidator>();

        using var provider = services.BuildServiceProvider();
        var behavior = provider.GetRequiredService<IPipelineBehavior<TestCommand, Result<int>>>();
        var nextCalled = false;

        var result = await behavior.Handle(
            new TestCommand(string.Empty),
            () =>
            {
                nextCalled = true;
                return Task.FromResult(Result.Success(1));
            },
            CancellationToken.None);

        Assert.False(nextCalled);
        var validationResult = Assert.IsType<IValidationResult>(result, exactMatch: false);
        var validationError = Assert.Single(validationResult.Errors);
        Assert.Equal("/Name", validationError.Pointer);
        Assert.Equal("Name is required", validationError.Detail);
    }

    private sealed record TestCommand(string Name) : ICommand<int>;

    private sealed class TestCommandValidator : AbstractValidator<TestCommand>
    {
        public TestCommandValidator()
        {
            RuleFor(command => command.Name)
                .NotEmpty()
                .WithMessage("Name is required");
        }
    }
}
