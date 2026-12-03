namespace Authors.Api;

/// <summary>The Books microservice, as seen by the Authors service.</summary>
public interface IBooksClient
{
    /// <summary>The books whose author name contains <paramref name="authorName"/>, as the JSON Books returns.</summary>
    Task<string> SearchByAuthorAsync(string authorName, CancellationToken ct = default);
}

/// <summary>
/// Microservice-to-microservice call over HTTP: GET {Services:BooksUrl}/books/search?author=...
/// The base address is set in Program.cs.
/// </summary>
public sealed class BooksClient(HttpClient http) : IBooksClient
{
    public Task<string> SearchByAuthorAsync(string authorName, CancellationToken ct = default) =>
        http.GetStringAsync($"books/search?author={Uri.EscapeDataString(authorName)}", ct);
}
