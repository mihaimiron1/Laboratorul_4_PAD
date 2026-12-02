namespace Books.Api;

/// <summary>A book as stored in DynamoDB and returned by the API.</summary>
public sealed record Book(string Id, string Title, string Author, int Year, string? Genre);

/// <summary>Body of POST /books and PUT /books/{id}.</summary>
public sealed record BookRequest(string? Title, string? Author, int Year, string? Genre);

/// <summary>Thrown when a request breaks a validation rule; mapped to HTTP 400.</summary>
public sealed class BookValidationException(IDictionary<string, string[]> errors)
    : Exception("The book is not valid.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
}
