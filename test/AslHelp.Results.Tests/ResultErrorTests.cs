using NUnit.Framework;

namespace AslHelp.Results.Tests;

[TestFixture]
public class ResultErrorTests
{
    [Test]
    public void ToString_WithMessage_PrintsFullTypeNameAndMessage()
    {
        var error = TestError.Failed("boom");

        Assert.That(error.ToString(), Is.EqualTo("AslHelp.Results.Tests.TestError: boom"));
    }
}
