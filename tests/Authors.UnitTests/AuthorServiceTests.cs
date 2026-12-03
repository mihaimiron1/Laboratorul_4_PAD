using Authors.Api;

namespace Authors.UnitTests;

/// <summary>
/// Unit tests: AuthorService alone, with an in-memory repository, an in-memory cache and a
/// fake Books service. No Docker, no network, no DynamoDB. See TESTS.md for what makes each test fail.
/// </summary>
public class AuthorServiceTests
{
    [Fact]
    public async Task Create_ValidAuthor_IsSavedWithTrimmedFields()
    {
        var (service, repository, _) = TestServices.Create();

        var author = await service.CreateAsync(new AuthorRequest("  George Orwell ", " UK ", 1903));

        Assert.False(string.IsNullOrWhiteSpace(author.Id));
        Assert.Equal("George Orwell", author.Name); // spaces trimmed
        Assert.Equal("UK", author.Country);
        Assert.Equal(author, await repository.GetAsync(author.Id));
    }

    [Fact]
    public async Task Create_BirthYearInTheFuture_IsRejected()
    {
        var (service, _, _) = TestServices.Create();
        var nextYear = TestServices.Today.Year + 1;

        var error = await Assert.ThrowsAsync<AuthorValidationException>(
            () => service.CreateAsync(new AuthorRequest("Someone", null, nextYear)));

        Assert.Contains("birthYear", error.Errors.Keys);
    }

    [Fact]
    public async Task Create_EmptyName_IsRejected()
    {
        var (service, repository, _) = TestServices.Create();

        var error = await Assert.ThrowsAsync<AuthorValidationException>(
            () => service.CreateAsync(new AuthorRequest("   ", "UK", 1903)));

        Assert.Contains("name", error.Errors.Keys);
        Assert.Empty(await repository.ListAsync(null)); // nothing was saved
    }

    [Fact]
    public async Task GetBooks_AsksBooksServiceForTheAuthorsName()
    {
        var (service, _, books) = TestServices.Create();
        var author = await service.CreateAsync(new AuthorRequest("George Orwell", "UK", 1903));

        var result = await service.GetBooksAsync(author.Id);
        var unknown = await service.GetBooksAsync("no-such-id");

        Assert.Equal(FakeBooksClient.Response, result);  // what Books answered, passed on unchanged
        Assert.Null(unknown);                             // unknown author -> 404, not a call to Books
        Assert.Equal(["George Orwell"], books.RequestedAuthors);
    }

    [Fact]
    public async Task Delete_RemovesAuthorFromCache()
    {
        var (service, _, _) = TestServices.Create();
        var author = await service.CreateAsync(new AuthorRequest("Frank Herbert", "USA", 1920));
        await service.GetAsync(author.Id); // now cached

        await service.DeleteAsync(author.Id);
        var afterDelete = await service.GetAsync(author.Id);

        Assert.False(afterDelete.FromCache);
        Assert.Null(afterDelete.Value); // the deleted author is not served from the cache
    }
}
