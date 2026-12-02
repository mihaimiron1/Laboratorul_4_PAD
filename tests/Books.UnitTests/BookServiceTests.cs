using Books.Api;

namespace Books.UnitTests;

/// <summary>
/// Unit tests: BookService alone, with an in-memory repository and an in-memory cache.
/// No Docker, no network, no DynamoDB. See TESTS.md for what makes each test fail.
/// </summary>
public class BookServiceTests
{
    [Fact]
    public async Task Create_ValidBook_IsSavedWithNewId()
    {
        var (service, repository) = TestServices.Create();

        var book = await service.CreateAsync(new BookRequest("  1984 ", "George Orwell", 1949, "Dystopia"));

        Assert.False(string.IsNullOrWhiteSpace(book.Id));
        Assert.Equal("1984", book.Title); // spaces trimmed
        var saved = await repository.GetAsync(book.Id);
        Assert.Equal(book, saved);
    }

    [Fact]
    public async Task Create_YearInTheFuture_IsRejected()
    {
        var (service, _) = TestServices.Create();
        var nextYear = TestServices.Today.Year + 1;

        var error = await Assert.ThrowsAsync<BookValidationException>(
            () => service.CreateAsync(new BookRequest("Future Book", "Someone", nextYear, null)));

        Assert.Contains("year", error.Errors.Keys);
    }

    [Fact]
    public async Task Create_EmptyTitle_IsRejected()
    {
        var (service, repository) = TestServices.Create();

        var error = await Assert.ThrowsAsync<BookValidationException>(
            () => service.CreateAsync(new BookRequest("   ", "George Orwell", 1949, null)));

        Assert.Contains("title", error.Errors.Keys);
        Assert.Empty(await repository.ListAsync(10)); // nothing was saved
    }

    [Fact]
    public async Task Get_SecondCall_IsServedFromCache()
    {
        var (service, repository) = TestServices.Create();
        var book = await service.CreateAsync(new BookRequest("Dune", "Frank Herbert", 1965, null));
        var readsBefore = repository.GetCalls;

        var first = await service.GetAsync(book.Id);
        var second = await service.GetAsync(book.Id);

        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(1, repository.GetCalls - readsBefore); // the database was read only once
    }

    [Fact]
    public async Task Update_RemovesOldVersionFromCache()
    {
        var (service, _) = TestServices.Create();
        var book = await service.CreateAsync(new BookRequest("Dune", "Frank Herbert", 1965, null));
        await service.GetAsync(book.Id); // now cached

        await service.UpdateAsync(book.Id, new BookRequest("Dune Messiah", "Frank Herbert", 1969, null));
        var afterUpdate = await service.GetAsync(book.Id);

        Assert.False(afterUpdate.FromCache);
        Assert.Equal("Dune Messiah", afterUpdate.Value!.Title);
    }
}
