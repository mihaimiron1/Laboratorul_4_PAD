using System.Net;
using System.Net.Http.Json;
using Books.Api;

namespace Books.IntegrationTests;

/// <summary>
/// Integration tests: real HTTP requests to the Books API, which talks to a real
/// DynamoDB Local and a real Valkey running in Docker. See TESTS.md for what makes each test fail.
/// </summary>
[Collection(BooksApiCollection.Name)]
public class BooksApiTests(BooksApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Client;

    [Fact]
    public async Task PostThenGet_ReturnsTheSameBook()
    {
        var created = await CreateAsync(new BookRequest("Brave New World", "Aldous Huxley", 1932, "Dystopia"));

        var response = await _client.GetAsync($"/books/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(created, await response.Content.ReadFromJsonAsync<Book>());
    }

    [Fact]
    public async Task Get_UnknownId_Returns404()
    {
        var response = await _client.GetAsync($"/books/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_InvalidBook_Returns400WithTheWrongField()
    {
        var response = await _client.PostAsJsonAsync("/books", new BookRequest("Book", "Author", 99999, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("year", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SearchByAuthor_ReturnsOnlyThatAuthorsBooks()
    {
        var author = $"Author {Guid.NewGuid():N}"; // unique, so other tests' books never match
        await CreateAsync(new BookRequest("First", author, 2001, null));
        await CreateAsync(new BookRequest("Second", author, 2005, null));
        await CreateAsync(new BookRequest("Other", "Someone Else", 2001, null));

        var books = await _client.GetFromJsonAsync<List<Book>>(
            $"/books/search?author={Uri.EscapeDataString(author.ToUpperInvariant())}");

        Assert.NotNull(books);
        Assert.Equal(["First", "Second"], books.Select(b => b.Title));
    }

    [Fact]
    public async Task SecondGet_IsServedFromCache()
    {
        var created = await CreateAsync(new BookRequest("The Hobbit", "J. R. R. Tolkien", 1937, "Fantasy"));

        var first = await _client.GetAsync($"/books/{created.Id}");
        var second = await _client.GetAsync($"/books/{created.Id}");

        Assert.Equal("MISS", first.Headers.GetValues("X-Cache").Single());
        Assert.Equal("HIT", second.Headers.GetValues("X-Cache").Single());
    }

    private async Task<Book> CreateAsync(BookRequest request)
    {
        var response = await _client.PostAsJsonAsync("/books", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Book>())!;
    }
}
