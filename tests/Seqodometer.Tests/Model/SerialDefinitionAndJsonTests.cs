using System.Text.Json;

namespace Seqodometer.Tests.Model;

public sealed class SerialDefinitionAndJsonTests
{
    [Fact]
    public void SegmentJsonConverter_Should_Deserialize_Type_Regardless_Of_Property_Position()
    {
        const string json = """
            {
              "name": "work-order",
              "displayName": "Work Order",
              "segments": [
                { "format": "yyyyMMdd", "type": "date" },
                { "text": "-", "type": "literal" },
                { "source": "machine", "type": "field", "inKey": true },
                { "symbols": ["AM", "PM"], "kind": "custom", "type": "disk" },
                { "kind": "digit", "type": "disk" }
              ],
              "period": "month",
              "start": "PM1"
            }
            """;

        var def = JsonSerializer.Deserialize<SerialDefinition>(json, SerialJson.Options);
        Assert.NotNull(def);
        Assert.Equal("work-order", def!.Name);
        Assert.Equal(SequencePeriod.Month, def.Period);
        Assert.Equal("PM1", def.Start);
        Assert.Collection(
            def.Segments,
            s => Assert.Equal(new DateSegment("yyyyMMdd"), s),
            s => Assert.Equal(new LiteralSegment("-"), s),
            s => Assert.Equal(new FieldSegment("machine", InKey: true), s),
            s =>
            {
                var disk = Assert.IsType<DiskSegment>(s);
                Assert.Equal(DiskKind.Custom, disk.Kind);
                Assert.Equal(["AM", "PM"], disk.Symbols!);
            },
            s => Assert.Equal(DiskSegment.Digit, s));
    }

    [Fact]
    public void Enums_Should_Always_Serialize_As_CamelCase_Under_Any_JsonSerializerOptions()
    {
        var pascalOptions = new JsonSerializerOptions { PropertyNamingPolicy = null };
        var snakeOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

        var def = new SerialDefinition
        {
            Name = "case-check",
            Period = SequencePeriod.Year,
            Segments = [DiskSegment.Alpha, DiskSegment.Custom("X", "Y")],
        };

        var jsonPascal = JsonSerializer.Serialize(def, pascalOptions);
        var jsonSnake = JsonSerializer.Serialize(def, snakeOptions);

        Assert.Contains("\"year\"", jsonPascal, StringComparison.Ordinal);
        Assert.Contains("\"alpha\"", jsonPascal, StringComparison.Ordinal);
        Assert.Contains("\"custom\"", jsonPascal, StringComparison.Ordinal);

        Assert.Contains("\"year\"", jsonSnake, StringComparison.Ordinal);
        Assert.Contains("\"alpha\"", jsonSnake, StringComparison.Ordinal);
        Assert.Contains("\"custom\"", jsonSnake, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"period": 1}""")]
    [InlineData("""{"period": "1"}""")]
    [InlineData("""{"period": "decade"}""")]
    public void Invalid_Enum_Json_Should_Throw_JsonException(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SerialDefinition>(json, SerialJson.Options));
    }

    [Theory]
    [InlineData("""{"text": "-"}""")]
    [InlineData("""{"type": "unknown", "text": "-"}""")]
    [InlineData("""{"type": "literal"}""")]
    [InlineData("""{"type": "field", "source": "x", "inKey": "yes"}""")]
    [InlineData("""{"type": "disk"}""")]
    public void Malformed_Segment_Json_Should_Throw_JsonException(string segmentJson)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SerialSegment>(segmentJson, SerialJson.Options));
    }
}
