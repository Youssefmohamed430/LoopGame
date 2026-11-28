using LoopGame.Application.Services.LearningAndContentServices;
using LoopGame.Domain.Enums;
using LoopGame.Domain.ValueObjects;

namespace LoopGame.Tests.Services;

public class ErrorClassificationServiceTests
{
    private readonly ErrorClassificationService _service = new();

    [Theory]
    [InlineData("CompilationError", TechnicalErrorType.CompilationError)]
    [InlineData("RuntimeError", TechnicalErrorType.RuntimeError)]
    [InlineData("Timeout", TechnicalErrorType.TimeoutError)]
    [InlineData("WrongAnswer", TechnicalErrorType.WrongAnswer)]
    [InlineData("ExecutionInfrastructureError", TechnicalErrorType.ExecutionInfrastructureError)]
    public void ClassifiesTechnicalOutcomeWithoutInferringLearningCategory(string status, TechnicalErrorType expected)
    {
        var result = _service.Classify([new TestCaseResult(1, false, string.Empty, 1, status)]);
        Assert.Equal(expected, result.ErrorType);
        Assert.Equal(LearningCategory.Unknown, result.Category);
        Assert.Equal(1, result.TaxonomyVersion);
        Assert.Equal("RuleBased", result.Source);
        Assert.True(result.IsConfirmed);
    }

    [Fact]
    public void EmptyResultsRemainUnknown()
    {
        var result = _service.Classify([]);
        Assert.Equal(TechnicalErrorType.Unknown, result.ErrorType);
        Assert.Equal(LearningCategory.Unknown, result.Category);
        Assert.False(result.IsConfirmed);
    }
}
