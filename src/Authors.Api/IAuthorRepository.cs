namespace Authors.Api;

/// <summary>Storage of authors. DynamoDB in the app, an in-memory fake in unit tests.</summary>
public interface IAuthorRepository
{
    Task<Author?> GetAsync(string id, CancellationToken ct = default);

    /// <summary>All authors, optionally only those whose name contains the given text (ignoring case).</summary>
    Task<IReadOnlyList<Author>> ListAsync(string? name, CancellationToken ct = default);

    Task PutAsync(Author author, CancellationToken ct = default);

    /// <summary>Returns false when no author had that id.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}
