using Lab4.Common;

namespace Authors.Api;

public static class AuthorEndpoints
{
    public static void MapAuthorEndpoints(this IEndpointRouteBuilder app)
    {
        var authors = app.MapGroup("/authors");

        authors.MapGet("/", async (AuthorRepository repo, string? name, CancellationToken ct) =>
            Results.Ok(await repo.ListAsync(name, ct)));

        authors.MapGet("/{id}", async (string id, AuthorRepository repo, JsonCache cache,
            HttpResponse response, CancellationToken ct) =>
        {
            var result = await cache.GetOrSetAsync($"author:{id}", () => repo.GetAsync(id, ct), ct);
            response.Headers["X-Cache"] = result.FromCache ? "HIT" : "MISS";
            return result.Value is null ? Results.NotFound() : Results.Ok(result.Value);
        });

        // Microservice-to-microservice call: the Authors service asks the Books service
        // for the books of this author.
        authors.MapGet("/{id}/books", async (string id, AuthorRepository repo,
            IHttpClientFactory http, CancellationToken ct) =>
        {
            var author = await repo.GetAsync(id, ct);
            if (author is null)
                return Results.NotFound();

            var client = http.CreateClient("books");
            var books = await client.GetStringAsync($"books/search?author={Uri.EscapeDataString(author.Name)}", ct);
            return Results.Content(books, "application/json");
        });

        authors.MapPost("/", async (AuthorRequest request, AuthorRepository repo, CancellationToken ct) =>
        {
            if (Validate(request) is { } errors)
                return Results.ValidationProblem(errors);

            var author = new Author(Guid.NewGuid().ToString(), request.Name!.Trim(), request.Country?.Trim(), request.BirthYear);
            await repo.PutAsync(author, ct);
            return Results.Created($"/authors/{author.Id}", author);
        });

        authors.MapPut("/{id}", async (string id, AuthorRequest request, AuthorRepository repo,
            JsonCache cache, CancellationToken ct) =>
        {
            if (Validate(request) is { } errors)
                return Results.ValidationProblem(errors);
            if (await repo.GetAsync(id, ct) is null)
                return Results.NotFound();

            var author = new Author(id, request.Name!.Trim(), request.Country?.Trim(), request.BirthYear);
            await repo.PutAsync(author, ct);
            await cache.RemoveAsync($"author:{id}", ct);
            return Results.Ok(author);
        });

        authors.MapDelete("/{id}", async (string id, AuthorRepository repo, JsonCache cache, CancellationToken ct) =>
        {
            if (!await repo.DeleteAsync(id, ct))
                return Results.NotFound();
            await cache.RemoveAsync($"author:{id}", ct);
            return Results.NoContent();
        });
    }

    private static Dictionary<string, string[]>? Validate(AuthorRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Name))
            errors["name"] = ["Name is required."];
        if (request.BirthYear is { } year && (year < 1 || year > DateTime.UtcNow.Year))
            errors["birthYear"] = [$"Birth year must be between 1 and {DateTime.UtcNow.Year}."];
        return errors.Count > 0 ? errors : null;
    }
}
