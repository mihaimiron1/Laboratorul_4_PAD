namespace Authors.Api;

/// <summary>An author as stored in DynamoDB and returned by the API.</summary>
public sealed record Author(string Id, string Name, string? Country, int? BirthYear);

/// <summary>Body of POST /authors and PUT /authors/{id}.</summary>
public sealed record AuthorRequest(string? Name, string? Country, int? BirthYear);
