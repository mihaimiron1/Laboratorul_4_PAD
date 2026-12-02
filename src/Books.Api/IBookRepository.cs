namespace Books.Api;

/// <summary>Storage of books. DynamoDB in the app, an in-memory fake in unit tests.</summary>
public interface IBookRepository
{
    Task<Book?> GetAsync(string id, CancellationToken ct = default);

    Task<IReadOnlyList<Book>> ListAsync(int limit, CancellationToken ct = default);

    /// <summary>
    /// Every filter is optional. author and title match a part of the text, ignoring case;
    /// year must match exactly.
    /// </summary>
    Task<IReadOnlyList<Book>> SearchAsync(string? author, int? year, string? title, CancellationToken ct = default);

    Task PutAsync(Book book, CancellationToken ct = default);

    /// <summary>Returns false when no book had that id.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}
