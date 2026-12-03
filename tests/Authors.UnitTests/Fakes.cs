using Authors.Api;
using Lab4.Common;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Authors.UnitTests;

/// <summary>Repository kept in a dictionary; counts reads so tests can see when the cache was used.</summary>
public sealed class InMemoryAuthorRepository : IAuthorRepository
{
    private readonly Dictionary<string, Author> _authors = new();

    public int GetCalls { get; private set; }

    public Task<Author?> GetAsync(string id, CancellationToken ct = default)
    {
        GetCalls++;
        return Task.FromResult(_authors.GetValueOrDefault(id));
    }

    public Task<IReadOnlyList<Author>> ListAsync(string? name, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Author>>(_authors.Values
            .Where(a => name is null || a.Name.Contains(name, StringComparison.OrdinalIgnoreCase))
            .ToList());

    public Task PutAsync(Author author, CancellationToken ct = default)
    {
        _authors[author.Id] = author;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string id, CancellationToken ct = default) => Task.FromResult(_authors.Remove(id));
}

/// <summary>Stands in for the Books service: remembers which author names it was asked for.</summary>
public sealed class FakeBooksClient : IBooksClient
{
    public const string Response = """[{"id":"1","title":"Animal Farm","author":"George Orwell","year":1945,"genre":null}]""";

    public List<string> RequestedAuthors { get; } = [];

    public Task<string> SearchByAuthorAsync(string authorName, CancellationToken ct = default)
    {
        RequestedAuthors.Add(authorName);
        return Task.FromResult(Response);
    }
}

/// <summary>A clock frozen at a fixed date, so year validation does not depend on when tests run.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public static class TestServices
{
    public static readonly DateTimeOffset Today = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    public static (AuthorService Service, InMemoryAuthorRepository Repository, FakeBooksClient Books) Create()
    {
        var repository = new InMemoryAuthorRepository();
        var books = new FakeBooksClient();
        IDistributedCache memoryCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var service = new AuthorService(repository, new JsonCache(memoryCache), books, new FixedTimeProvider(Today));
        return (service, repository, books);
    }
}
