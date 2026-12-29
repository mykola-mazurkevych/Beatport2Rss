// ReSharper disable NotAccessedPositionalProperty.Local

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Pagination.EntityFrameworkCore.Services;
using Beatport2Rss.Common.Pagination.Models;
using Beatport2Rss.Common.SharedKernel.Interfaces;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Beatport2Rss.Common.Pagination.EntityFrameworkCore.IntegrationTests.Services;

public sealed class CursorPageBuilderTests : IAsyncLifetime
{
    private const int Size = 5;

    private static readonly JsonSerializerOptions JsonSerializerOptions = new() { Converters = { new PersonIdJsonConverter() } };

    private readonly List<Person> _persons = [];
    private readonly TestDbContext _dbContext;
    private readonly CursorEncoder _cursorEncoder;
    private readonly CursorPageBuilder _pageBuilder;

    public CursorPageBuilderTests()
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _dbContext = new TestDbContext(options);

        _cursorEncoder = new CursorEncoder(Microsoft.Extensions.Options.Options.Create(JsonSerializerOptions));
        _pageBuilder = new CursorPageBuilder(_cursorEncoder);
    }

    public async ValueTask InitializeAsync()
    {
        _persons.AddRange(await ReadPersonsAsync());
        await _dbContext.Persons.AddRangeAsync(_persons);
        await _dbContext.SaveChangesAsync();
    }

    [Fact]
    public async Task BuildAsync_WithoutCursors_Page1Returned()
    {
        var pagination = new CursorPaginationParameters(
            Size,
            next: null,
            previous: null);
        var page = await _pageBuilder.BuildAsync<Person, PersonId>(
            _dbContext.Persons,
            pagination,
            cancellationToken: TestContext.Current.CancellationToken);

        var dtos = page.Dtos
            .Select(person => new PersonPaginableDto(
                person.Id,
                person.Name,
                person.Age,
                person.CreatedAt))
            .ToList();

        Assert.Equal(Size, dtos.Count);
        Assert.Contains(dtos, p => p.Id.Value == 1);
        Assert.Contains(dtos, p => p.Id.Value == 2);
        Assert.Contains(dtos, p => p.Id.Value == 3);
        Assert.Contains(dtos, p => p.Id.Value == 4);
        Assert.Contains(dtos, p => p.Id.Value == 5);
        Assert.Equal(Size, page.Info.Size);
        Assert.Equal(Size, page.Info.ItemsCount);
        Assert.Equal(_dbContext.Persons.Count(), page.Info.TotalItemsCount);
        Assert.NotNull(page.Info.Next);
        var nextPageCursor = _cursorEncoder.Decode<PersonId>(page.Info.Next);
        Assert.NotNull(nextPageCursor);
        Assert.Equal(5, nextPageCursor.Id.Value);
        Assert.Null(page.Info.Previous);
    }

    [Fact]
    public async Task BuildAsync_WithNextCursor_Page2Returned()
    {
        var page1LastPerson = _persons[Size - 1];
        var pagination = new CursorPaginationParameters(
            Size,
            next: _cursorEncoder.Encode(new Cursor<PersonId>(page1LastPerson.CreatedAt, page1LastPerson.Id)),
            previous: null);
        var page = await _pageBuilder.BuildAsync<Person, PersonId>(
            _dbContext.Persons,
            pagination,
            TestContext.Current.CancellationToken);

        var dtos = page.Dtos
            .Select(person => new PersonPaginableDto(
                person.Id,
                person.Name,
                person.Age,
                person.CreatedAt))
            .ToList();

        Assert.Equal(Size, dtos.Count);
        Assert.Contains(dtos, p => p.Id.Value == 6);
        Assert.Contains(dtos, p => p.Id.Value == 7);
        Assert.Contains(dtos, p => p.Id.Value == 8);
        Assert.Contains(dtos, p => p.Id.Value == 9);
        Assert.Contains(dtos, p => p.Id.Value == 10);
        Assert.Equal(Size, page.Info.Size);
        Assert.Equal(Size, page.Info.ItemsCount);
        Assert.Equal(_dbContext.Persons.Count(), page.Info.TotalItemsCount);
        Assert.NotNull(page.Info.Next);
        var nextPageCursor = _cursorEncoder.Decode<PersonId>(page.Info.Next);
        Assert.NotNull(nextPageCursor);
        Assert.Equal(10, nextPageCursor.Id.Value);
        Assert.NotNull(page.Info.Previous);
        var previousPageCursor = _cursorEncoder.Decode<PersonId>(page.Info.Previous);
        Assert.NotNull(previousPageCursor);
        Assert.Equal(6, previousPageCursor.Id.Value);
    }

    [Fact]
    public async Task BuildAsync_WithPreviousCursor_Page1Returned()
    {
        var page2FirstPerson = _persons[Size];
        var pagination = new CursorPaginationParameters(
            Size,
            next: null,
            previous: _cursorEncoder.Encode(new Cursor<PersonId>(page2FirstPerson.CreatedAt, page2FirstPerson.Id)));
        var page = await _pageBuilder.BuildAsync<Person, PersonId>(
            _dbContext.Persons,
            pagination,
            TestContext.Current.CancellationToken);

        var dtos = page.Dtos
            .Select(person => new PersonPaginableDto(
                person.Id,
                person.Name,
                person.Age,
                person.CreatedAt))
            .ToList();

        Assert.Equal(Size, dtos.Count);
        Assert.Contains(dtos, p => p.Id.Value == 1);
        Assert.Contains(dtos, p => p.Id.Value == 2);
        Assert.Contains(dtos, p => p.Id.Value == 3);
        Assert.Contains(dtos, p => p.Id.Value == 4);
        Assert.Contains(dtos, p => p.Id.Value == 5);
        Assert.Equal(Size, page.Info.Size);
        Assert.Equal(Size, page.Info.ItemsCount);
        Assert.Equal(_dbContext.Persons.Count(), page.Info.TotalItemsCount);
        Assert.NotNull(page.Info.Next);
        var nextPageCursor = _cursorEncoder.Decode<PersonId>(page.Info.Next);
        Assert.NotNull(nextPageCursor);
        Assert.Equal(5, nextPageCursor.Id.Value);
        Assert.Null(page.Info.Previous);
    }

    [Fact(Skip = "Sorting does not work for now.")]
    public async Task BuildAsync_WhenSortedByNameAscending_AndWithoutCursors_Page1Returned()
    {
        var pagination = new CursorPaginationParameters(
            Size,
            next: null,
            previous: null);
        var page = await _pageBuilder.BuildAsync<Person, PersonId>(
            _dbContext.Persons,
            pagination,
            cancellationToken: TestContext.Current.CancellationToken);

        var dtos = page.Dtos
            .Select(person => new PersonPaginableDto(
                person.Id,
                person.Name,
                person.Age,
                person.CreatedAt))
            .ToList();

        Assert.Equal(Size, dtos.Count);
        Assert.Contains(dtos, p => p.Id.Value == 14); // Amelia
        Assert.Contains(dtos, p => p.Id.Value == 1); // Andrew
        Assert.Contains(dtos, p => p.Id.Value == 8); // Ava
        Assert.Contains(dtos, p => p.Id.Value == 17); // Benjamin
        Assert.Contains(dtos, p => p.Id.Value == 16); // Charlotte
        Assert.Equal(Size, page.Info.Size);
        Assert.Equal(Size, page.Info.ItemsCount);
        Assert.Equal(_dbContext.Persons.Count(), page.Info.TotalItemsCount);
        Assert.NotNull(page.Info.Next);
        var nextPageCursor = _cursorEncoder.Decode<PersonId>(page.Info.Next);
        Assert.NotNull(nextPageCursor);
        Assert.Equal(16, nextPageCursor.Id.Value);
        Assert.Null(page.Info.Previous);
    }

    [Theory]
    [InlineData(null, 20)]
    [InlineData(0, 1)]
    [InlineData(101, 100)]
    public async Task BuildAsync_UsesNormalizedPageSize(int? requestedSize, int expectedSize)
    {
        var pagination = new CursorPaginationParameters(requestedSize, next: null, previous: null);
        var page = await _pageBuilder.BuildAsync<Person, PersonId>(
            _dbContext.Persons,
            pagination,
            TestContext.Current.CancellationToken);

        Assert.Equal(expectedSize, page.Info.Size);
        Assert.Equal(Math.Min(expectedSize, _persons.Count), page.Info.ItemsCount);
    }

    public async ValueTask DisposeAsync()
    {
        await _dbContext.DisposeAsync();
    }

    private static async Task<IEnumerable<Person>> ReadPersonsAsync()
    {
        const int indexId = 0;
        const int indexName = 1;
        const int indexAge = 2;
        const int indexCreatedAt = 3;

        var dataFilePath = Path.Combine(
            AppContext.BaseDirectory,
            "Services",
            "PageBuilderTestsData.csv");
        var lines = await File.ReadAllLinesAsync(dataFilePath);

        var persons = lines
            .Select(line =>
            {
                var properties = line.Split(',');
                var person = new Person(
                    PersonId.Create(int.Parse(properties[indexId], provider: CultureInfo.InvariantCulture)),
                    properties[indexName],
                    int.Parse(properties[indexAge], provider: CultureInfo.InvariantCulture),
                    new DateTimeOffset(DateTime.ParseExact(properties[indexCreatedAt], "yyyy-MM-dd", CultureInfo.InvariantCulture)));

                return person;
            });

        return persons;
    }

    private readonly record struct PersonId :
        IId<PersonId>
    {
        private PersonId(int value) =>
            Value = value;

        public int Value { get; }

        public static bool operator <(PersonId left, PersonId right) => left.Value < right.Value;
        public static bool operator >(PersonId left, PersonId right) => left.Value > right.Value;
        public static bool operator <=(PersonId left, PersonId right) => left.Value <= right.Value;
        public static bool operator >=(PersonId left, PersonId right) => left.Value >= right.Value;

        public static PersonId Create(int value) =>
            new(value);

        public int CompareTo(PersonId other) =>
            Value.CompareTo(other.Value);
    }

    private sealed class PersonIdJsonConverter :
        JsonConverter<PersonId>
    {
        public override PersonId Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options) =>
            PersonId.Create(reader.GetInt32());

        public override void Write(
            Utf8JsonWriter writer,
            PersonId value,
            JsonSerializerOptions options) =>
            writer.WriteNumberValue(value.Value);
    }

    private sealed record Person(
        PersonId Id,
        string Name,
        int Age,
        DateTimeOffset CreatedAt) :
        IPaginable<PersonId>;

    private sealed record PersonPaginableDto(
        PersonId Id,
        string Name,
        int Age,
        DateTimeOffset CreatedAt) :
        IPaginable<PersonId>;

    private sealed class TestDbContext(
        DbContextOptions<TestDbContext> options) :
        DbContext(options)
    {
        public DbSet<Person> Persons =>
            Set<Person>();
    }
}
