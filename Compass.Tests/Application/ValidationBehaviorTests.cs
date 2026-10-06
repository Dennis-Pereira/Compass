using Compass.Application.Behaviors;
using FluentValidation;

namespace Compass.Tests.Application;

public class ValidationBehaviorTests
{
    public sealed record TestRequest(string? Name, string? Code);

    private static readonly IValidator<TestRequest>[] Validators =
    [
        new InlineValidator<TestRequest> { v => v.RuleFor(x => x.Name).NotEmpty().MaximumLength(3) },
        new InlineValidator<TestRequest> { v => v.RuleFor(x => x.Code).NotEmpty() }
    ];

    [Fact]
    public async Task InvalidRequest_DoesNotReachHandler_AndCollectsAllFailures()
    {
        var handlerCalled = false;
        var behavior = new ValidationBehavior<TestRequest, string>(Validators);

        var exception = await Assert.ThrowsAsync<ValidationException>(() => behavior.Handle(
            new TestRequest(null, null),
            () => { handlerCalled = true; return Task.FromResult("handled"); },
            default));

        Assert.False(handlerCalled);
        Assert.Equal(["Name", "Code"], exception.Errors.Select(e => e.PropertyName));
    }

    [Fact]
    public async Task ValidRequest_ReachesHandler()
    {
        var behavior = new ValidationBehavior<TestRequest, string>(Validators);

        var result = await behavior.Handle(new TestRequest("abc", "X"), () => Task.FromResult("handled"), default);

        Assert.Equal("handled", result);
    }
}
