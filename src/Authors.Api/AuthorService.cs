using Lab4.Common;

namespace Authors.Api;

/// <summary>
/// Business rules for authors: validation, cache-aside for single authors
/// (key author:{id}) and the call to the Books service for an author's books.
/// </summary>
public sealed class AuthorService(IAuthorRepository repository, JsonCache cache, IBooksClient books, TimeProvider time)
{
    public Task<Cached<Author?>> GetAsync(string id, CancellationToken ct = default) =>
        cache.GetOrSetAsync($"author:{id}", () => repository.GetAsync(id, ct), ct);

    public Task<IReadOnlyList<Author>> ListAsync(string? name, CancellationToken ct = default) =>
        repository.ListAsync(name, ct);

    /// <summary>The author's books, asked from the Books service by the author's name; null when the author does not exist.</summary>
    public async Task<string?> GetBooksAsync(string id, CancellationToken ct = default)
    {
        var author = await repository.GetAsync(id, ct);
        return author is null ? null : await books.SearchByAuthorAsync(author.Name, ct);
    }

    public async Task<Author> CreateAsync(AuthorRequest request, CancellationToken ct = default)
    {
        Validate(request);
        var author = ToAuthor(Guid.NewGuid().ToString(), request);
        await repository.PutAsync(author, ct);
        return author;
    }

    /// <summary>Returns null when the author does not exist.</summary>
    public async Task<Author?> UpdateAsync(string id, AuthorRequest request, CancellationToken ct = default)
    {
        Validate(request);
        if (await repository.GetAsync(id, ct) is null)
            return null;

        var author = ToAuthor(id, request);
        await repository.PutAsync(author, ct);
        await cache.RemoveAsync($"author:{id}", ct);
        return author;
    }

    /// <summary>Returns false when the author does not exist.</summary>
    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        var deleted = await repository.DeleteAsync(id, ct);
        if (deleted)
            await cache.RemoveAsync($"author:{id}", ct);
        return deleted;
    }

    private static Author ToAuthor(string id, AuthorRequest request) => new(
        id,
        request.Name!.Trim(),
        string.IsNullOrWhiteSpace(request.Country) ? null : request.Country.Trim(),
        request.BirthYear);

    private void Validate(AuthorRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var currentYear = time.GetUtcNow().Year;

        if (string.IsNullOrWhiteSpace(request.Name))
            errors["name"] = ["Name is required."];

        if (request.BirthYear is { } year && (year < 1 || year > currentYear))
            errors["birthYear"] = [$"Birth year must be between 1 and {currentYear}."];

        if (errors.Count > 0)
            throw new AuthorValidationException(errors);
    }
}
