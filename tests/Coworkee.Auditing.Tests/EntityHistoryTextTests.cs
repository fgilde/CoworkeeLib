using Coworkee.Auditing.History;

namespace Coworkee.Auditing.Tests;

public sealed class EntityHistoryTextTests
{
    [Theory]
    [InlineData("\"plain\"", "plain")]
    [InlineData("32.00000000", "32")]
    // a time series is a text column with a number per month: read as months, not as JSON
    [InlineData("\"{\\\"2026-01\\\":12400.00,\\\"2026-02\\\":null}\"", "2026-01: 12400, 2026-02: -")]
    [InlineData("{\"a\":1}", "a: 1")]
    // text that only looks like JSON, or JSON with other values, stays as it is
    [InlineData("\"{not json\"", "{not json")]
    [InlineData("\"{\\\"name\\\":\\\"x\\\"}\"", "{\"name\":\"x\"}")]
    [InlineData("\"{}\"", "{}")]
    public void A_recorded_value_reads_as_text(string json, string text) => EntityHistoryTexts.Plain(json).ShouldBe(text);
}
