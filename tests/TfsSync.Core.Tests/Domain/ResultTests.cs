using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Domain;

public sealed class ResultTests
{
    private static readonly ValidationIssue SampleIssue = new()
    {
        Severity = ValidationSeverity.Error,
        Code = "TFSSYNC0001",
        Message = "Sample failure.",
    };

    [Fact]
    public void Ok_WithValue_ReturnsSuccessfulResult()
    {
        Result<string> result = Result.Ok("payload");

        result.IsSuccess.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
        result.Value.ShouldBe("payload");
        result.Issues.ShouldBeEmpty();
    }

    [Fact]
    public void Ok_WithNullValue_ThrowsArgumentNullException()
    {
        Should.Throw<ArgumentNullException>(() => Result.Ok<string>(null!));
    }

    [Fact]
    public void Fail_WithIssues_ReturnsFailureAndPreservesIssues()
    {
        Result<string> result = Result.Fail<string>([SampleIssue]);

        result.IsSuccess.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldHaveSingleItem().ShouldBe(SampleIssue);
    }

    [Fact]
    public void Fail_WithoutIssues_ThrowsArgumentException()
    {
        Should.Throw<ArgumentException>(() => Result.Fail<string>([]));
    }

    [Fact]
    public void Value_OnFailedResult_ThrowsInvalidOperationException()
    {
        Result<int> result = Result.Fail<int>([SampleIssue]);

        Should.Throw<InvalidOperationException>(() => _ = result.Value);
    }
}
