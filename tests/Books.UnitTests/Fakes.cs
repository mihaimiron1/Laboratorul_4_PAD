using Books.Api;
using Lab4.Common;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Books.UnitTests;

/// <summary>Repository kept in a dictionary; counts reads so tests can see when the cache was used.</summary>
public sealed class InMemoryBookRepository : IBookRepository
{
    private readonly Dictionary<string, Book> _books = new();

    public int GetCalls { get; private set; }

    public Task<Book?> GetAsync(string id, CancellationToken ct = default)
    {
        GetCalls++;
        return Task.FromResult(_books.GetValueOrDefault(id));
    }

    public Task<IReadOnlyList<Book>> ListAsync(int limit, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Book>>(_books.Values.Take(limit).ToList());

    public Task<IReadOnlyList<Book>> SearchAsync(string? author, int? year, string? title, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Book>>(_books.Values
            .Where(b => author is null || b.Author.Contains(author, StringComparison.OrdinalIgnoreCase))
            .Where(b => year is null || b.Year == year)
            .Where(b => title is null || b.Title.Contains(title, StringComparison.OrdinalIgnoreCase))
            .ToList());

    public Task PutAsync(Book book, CancellationToken ct = default)
    {
        _books[book.Id] = book;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string id, CancellationToken ct = default) => Task.FromResult(_books.Remove(id));
}

/// <summary>A clock frozen at a fixed date, so year validation does not depend on when tests run.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public static class TestServices
{
    public static readonly DateTimeOffset Today = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    public static (BookService Service, InMemoryBookRepository Repository) Create()
    {
        var repository = new InMemoryBookRepository();
        IDistributedCache memoryCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var service = new BookService(repository, new JsonCache(memoryCache), new FixedTimeProvider(Today));
        return (service, repository);
    }
}
