using Lab4.Common;

namespace Books.Api;

/// <summary>
/// Business rules for books: validation and cache-aside on top of the repository.
///
/// Cache keys:
///   book:{id}                         one book
///   list:{generation} / search:{generation}:...   lists and search results
/// Every write changes the "generation", so all cached lists and searches become stale
/// at once, while single books are removed one by one.
/// </summary>
public sealed class BookService(IBookRepository repository, JsonCache cache, TimeProvider time)
{
    public const int MaxTitleLength = 200;
    private const string GenerationKey = "books:generation";

    public Task<Cached<Book?>> GetAsync(string id, CancellationToken ct = default) =>
        cache.GetOrSetAsync($"book:{id}", () => repository.GetAsync(id, ct), ct);

    public async Task<Cached<IReadOnlyList<Book>>> ListAsync(int limit, CancellationToken ct = default)
    {
        var generation = await cache.GetStringAsync(GenerationKey, ct);
        return await cache.GetOrSetAsync($"list:{generation}:{limit}", () => repository.ListAsync(limit, ct), ct);
    }

    public async Task<Cached<IReadOnlyList<Book>>> SearchAsync(string? author, int? year, string? title, CancellationToken ct = default)
    {
        var generation = await cache.GetStringAsync(GenerationKey, ct);
        var key = $"search:{generation}:{Normalize(author)}:{year}:{Normalize(title)}";
        return await cache.GetOrSetAsync(key, () => repository.SearchAsync(author, year, title, ct), ct);
    }

    public async Task<Book> CreateAsync(BookRequest request, CancellationToken ct = default)
    {
        Validate(request);
        var book = new Book(Guid.NewGuid().ToString(), request.Title!.Trim(), request.Author!.Trim(),
            request.Year, string.IsNullOrWhiteSpace(request.Genre) ? null : request.Genre.Trim());
        await repository.PutAsync(book, ct);
        await InvalidateListsAsync(ct);
        return book;
    }

    /// <summary>Returns null when the book does not exist.</summary>
    public async Task<Book?> UpdateAsync(string id, BookRequest request, CancellationToken ct = default)
    {
        Validate(request);
        if (await repository.GetAsync(id, ct) is null)
            return null;

        var book = new Book(id, request.Title!.Trim(), request.Author!.Trim(),
            request.Year, string.IsNullOrWhiteSpace(request.Genre) ? null : request.Genre.Trim());
        await repository.PutAsync(book, ct);
        await cache.RemoveAsync($"book:{id}", ct);
        await InvalidateListsAsync(ct);
        return book;
    }

    /// <summary>Returns false when the book does not exist.</summary>
    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        var deleted = await repository.DeleteAsync(id, ct);
        if (deleted)
        {
            await cache.RemoveAsync($"book:{id}", ct);
            await InvalidateListsAsync(ct);
        }
        return deleted;
    }

    private void Validate(BookRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var currentYear = time.GetUtcNow().Year;

        if (string.IsNullOrWhiteSpace(request.Title))
            errors["title"] = ["Title is required."];
        else if (request.Title.Trim().Length > MaxTitleLength)
            errors["title"] = [$"Title must have at most {MaxTitleLength} characters."];

        if (string.IsNullOrWhiteSpace(request.Author))
            errors["author"] = ["Author is required."];

        if (request.Year < 1 || request.Year > currentYear + 1)
            errors["year"] = [$"Year must be between 1 and {currentYear}."];

        if (errors.Count > 0)
            throw new BookValidationException(errors);
    }

    private Task InvalidateListsAsync(CancellationToken ct) =>
        cache.SetStringAsync(GenerationKey, Guid.NewGuid().ToString("N"), ct);

    private static string Normalize(string? text) => text?.Trim().ToLowerInvariant() ?? "";
}
