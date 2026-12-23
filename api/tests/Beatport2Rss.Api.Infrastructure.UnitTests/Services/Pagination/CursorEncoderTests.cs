using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Api.Infrastructure.Services.Querying.Paging;
using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Pagination.EntityFrameworkCore;

using Bogus;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.UnitTests.Services.Pagination;

public sealed class CursorEncoderTests
{
    private static readonly JsonSerializerOptions JsonSerializerOptions = new() { Converters = { new IntIdJsonConverter(), new GuidIdJsonConverter(), } };

    private readonly Faker _faker = new();
    private readonly CursorEncoder _cursorEncoder = new(Microsoft.Extensions.Options.Options.Create(JsonSerializerOptions));

    [Fact]
    public void EncodeAndDecode_WhenIdIsInt_ShouldSucceed()
    {
        var createdAt = _faker.Date.RecentOffset();
        var intId = IntId.Create(_faker.Random.Int());
        var cursor = new Cursor<IntId>(createdAt, intId);

        var encodedCursor = _cursorEncoder.Encode(cursor);
        var decodedCursor = _cursorEncoder.Decode<IntId>(encodedCursor);

        Assert.NotNull(decodedCursor);
        Assert.Equal(createdAt, decodedCursor.CreatedAt);
        Assert.Equal(intId, decodedCursor.Id);
    }

    [Fact]
    public void EncodeAndDecode_WhenIdIsGuid_ShouldSucceed()
    {
        var createdAt = _faker.Date.RecentOffset();
        var guidId = GuidId.Create(_faker.Random.Guid());
        var cursor = new Cursor<GuidId>(createdAt, guidId);

        var encodedCursor = _cursorEncoder.Encode(cursor);
        var decodedCursor = _cursorEncoder.Decode<GuidId>(encodedCursor);

        Assert.NotNull(decodedCursor);
        Assert.Equal(createdAt, decodedCursor.CreatedAt);
        Assert.Equal(guidId, decodedCursor.Id);
    }

    [Fact]
    public void UserPlanCursor_PreservesExistingWireFormat()
    {
        const string linuxCursor = "ewogICJjcmVhdGVkQXQiOiAiMjAyNi0wMS0wMlQwMzowNDowNSswMDowMCIsCiAgImlkIjogIjEyMzQ1Njc4LTEyMzQtNTY3OC05YWJjLTEyMzQ1Njc4OWFiYyIKfQ";
        const string windowsCursor = "ew0KICAiY3JlYXRlZEF0IjogIjIwMjYtMDEtMDJUMDM6MDQ6MDUrMDA6MDAiLA0KICAiaWQiOiAiMTIzNDU2NzgtMTIzNC01Njc4LTlhYmMtMTIzNDU2Nzg5YWJjIg0KfQ";
        var options = new JsonSerializerOptions();
        options.Configure();
        var encoder = new CursorEncoder(Microsoft.Extensions.Options.Options.Create(options));
        var expected = new Cursor<UserPlanId>(
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            UserPlanId.Create(Guid.Parse("12345678-1234-5678-9abc-123456789abc")));

        Assert.Equal(expected, encoder.Decode<UserPlanId>(linuxCursor));
        Assert.Equal(expected, encoder.Decode<UserPlanId>(windowsCursor));
        Assert.Equal(OperatingSystem.IsWindows() ? windowsCursor : linuxCursor, encoder.Encode(expected));
    }

    private readonly record struct IntId :
        IId<IntId>
    {
        private IntId(int value) =>
            Value = value;

        public int Value { get; }

        public static bool operator <(IntId left, IntId right) => left.Value < right.Value;
        public static bool operator >(IntId left, IntId right) => left.Value > right.Value;
        public static bool operator <=(IntId left, IntId right) => left.Value <= right.Value;
        public static bool operator >=(IntId left, IntId right) => left.Value >= right.Value;

        public static IntId Create(int value) =>
            new(value);

        public int CompareTo(IntId other) => Value.CompareTo(other.Value);
    }

    private readonly record struct GuidId :
        IId<GuidId>
    {
        private GuidId(Guid value) =>
            Value = value;

        public Guid Value { get; }

        public static bool operator <(GuidId left, GuidId right) => left.Value < right.Value;
        public static bool operator >(GuidId left, GuidId right) => left.Value > right.Value;
        public static bool operator <=(GuidId left, GuidId right) => left.Value <= right.Value;
        public static bool operator >=(GuidId left, GuidId right) => left.Value >= right.Value;

        public static GuidId Create(Guid value) =>
            new(value);

        public int CompareTo(GuidId other) => Value.CompareTo(other.Value);
    }

    private sealed class IntIdJsonConverter :
        JsonConverter<IntId>
    {
        public override IntId Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options) =>
            IntId.Create(reader.GetInt32());

        public override void Write(
            Utf8JsonWriter writer,
            IntId value,
            JsonSerializerOptions options) =>
            writer.WriteNumberValue(value.Value);
    }

    private sealed class GuidIdJsonConverter :
        JsonConverter<GuidId>
    {
        public override GuidId Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options) =>
            GuidId.Create(reader.GetGuid());

        public override void Write(
            Utf8JsonWriter writer,
            GuidId value,
            JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Value);
    }
}
