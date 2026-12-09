using System.Text;
using System.Text.Json;
using GedFire.Cli;

namespace GedCore.Tests;

public class ToolCallArgumentsReaderTests
{
    [Fact]
    public async Task StreamReaderKeepsArgumentTypesAndLeavesTheStreamOpen()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("""{"query":"Mara Example","maxResults":8,"hints":{"birth":{"year":1800}}}"""));

        var arguments = await ToolCallArgumentsReader.ReadAsync(stream);

        Assert.Equal("Mara Example", arguments["query"].GetString());
        Assert.Equal(8, arguments["maxResults"].GetInt32());
        Assert.Equal(1800, arguments["hints"].GetProperty("birth").GetProperty("year").GetInt32());
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task NonAsciiText_IsReadAsUtf8_WithOrWithoutAByteOrderMark()
    {
        byte[] json = Encoding.UTF8.GetBytes("""{"text":"£640 — née"}""");
        using var plain = new MemoryStream(json);
        using var marked = new MemoryStream([.. Encoding.UTF8.Preamble, .. json]);

        Assert.Equal("£640 — née", (await ToolCallArgumentsReader.ReadAsync(plain))["text"].GetString());
        Assert.Equal("£640 — née", (await ToolCallArgumentsReader.ReadAsync(marked))["text"].GetString());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{\"query\":\"first\",\"query\":\"second\"}")]
    public async Task InvalidOrAmbiguousObjectsAreRejected(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        await Assert.ThrowsAnyAsync<JsonException>(() => ToolCallArgumentsReader.ReadAsync(stream));
    }
}