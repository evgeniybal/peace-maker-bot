using Mediator.Api.Services;
using Xunit;

namespace Mediator.Api.Tests;

public class SlugTests
{
    [Theory]
    [InlineData("Уборка", "уборка")]
    [InlineData("Отпуск летом", "отпуск-летом")]
    [InlineData("Ёлка и ёжик", "елка-и-ежик")]
    [InlineData("Деньги!!! (опять)", "деньги-опять")]
    [InlineData("  weird   spacing  ", "weird-spacing")]
    [InlineData("!!!", "")]
    public void Make_NormalizesLikePythonSafeFilename(string input, string expected) =>
        Assert.Equal(expected, Slug.Make(input));
}
