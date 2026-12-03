using System.Net;
using System.Net.Http.Json;
using System.Web;
using Authors.Api;

namespace Authors.IntegrationTests;

/// <summary>
/// Integration tests: real HTTP requests to the Authors API, which talks to a real
/// DynamoDB Local and a real Valkey running in Docker, and sends real HTTP requests to a
/// fake Books service. See TESTS.md for what makes each test fail.
/// </summary>
[Collection(AuthorsApiCollection.Name)]
public class AuthorsApiTests(AuthorsApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Client;

    [Fact]
    public async Task PostThenGet_ReturnsTheSameAuthor()
    {
        var created = await CreateAsync(new AuthorRequest("Jane Austen", "UK", 1775));

        var response = await _client.GetAsync($"/authors/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(created, await response.Content.ReadFromJsonAsync<Author>());
    }

    [Fact]
    public async Task Post_InvalidAuthor_Returns400WithTheWrongField()
    {
        var response = await _client.PostAsJsonAsync("/authors", new AuthorRequest("Someone", null, 99999));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("birthYear", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ListByName_IgnoresCaseAndReturnsOnlyMatches()
    {
        var family = $"Family{Guid.NewGuid():N}"; // unique, so other tests' authors never match
        await CreateAsync(new AuthorRequest($"Ana {family}", null, null));
        await CreateAsync(new AuthorRequest($"Bob {family}", null, null));
        await CreateAsync(new AuthorRequest("Someone Else", null, null));

        var authors = await _client.GetFromJsonAsync<List<Author>>(
            $"/authors?name={Uri.EscapeDataString(family.ToUpperInvariant())}");

        Assert.NotNull(authors);
        Assert.Equal([$"Ana {family}", $"Bob {family}"], authors.Select(a => a.Name));
    }

    [Fact]
    public async Task Get_IsCached_AndUpdateClearsTheCache()
    {
        var created = await CreateAsync(new AuthorRequest("Lev Tolstoi", "Russia", 1828));

        var first = await _client.GetAsync($"/authors/{created.Id}");
        var second = await _client.GetAsync($"/authors/{created.Id}");
        await _client.PutAsJsonAsync($"/authors/{created.Id}", new AuthorRequest("Leo Tolstoy", "Russia", 1828));
        var third = await _client.GetAsync($"/authors/{created.Id}");

        Assert.Equal("MISS", first.Headers.GetValues("X-Cache").Single());   // from DynamoDB
        Assert.Equal("HIT", second.Headers.GetValues("X-Cache").Single());   // from Valkey
        Assert.Equal("MISS", third.Headers.GetValues("X-Cache").Single());   // the update removed it from Valkey
        Assert.Equal("Leo Tolstoy", (await third.Content.ReadFromJsonAsync<Author>())!.Name);
    }

    [Fact]
    public async Task GetAuthorBooks_AsksBooksServiceByTheAuthorsName()
    {
        var created = await CreateAsync(new AuthorRequest("Mihail Sadoveanu", "Romania", 1880));
        var requestsBefore = fixture.Books.Requests.Count;

        var response = await _client.GetAsync($"/authors/{created.Id}/books");
        var unknown = await _client.GetAsync($"/authors/{Guid.NewGuid()}/books");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FakeBooksService.Response, await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var request = Assert.Single(fixture.Books.Requests.Skip(requestsBefore)); // only the known author reached Books
        Assert.Equal("/books/search", request.AbsolutePath);
        Assert.Equal("Mihail Sadoveanu", HttpUtility.ParseQueryString(request.Query)["author"]);
    }

    private async Task<Author> CreateAsync(AuthorRequest request)
    {
        var response = await _client.PostAsJsonAsync("/authors", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Author>())!;
    }
}
