namespace Authors.Api;

public static class AuthorEndpoints
{
    public static void MapAuthorEndpoints(this IEndpointRouteBuilder app)
    {
        var authors = app.MapGroup("/authors");

        authors.MapGet("/", async (AuthorService service, string? name, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(name, ct)));

        authors.MapGet("/{id}", async (string id, AuthorService service, HttpResponse response, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct);
            // X-Cache: HIT when the answer came from Valkey/Redis, MISS when it came from DynamoDB.
            response.Headers["X-Cache"] = result.FromCache ? "HIT" : "MISS";
            return result.Value is null ? Results.NotFound() : Results.Ok(result.Value);
        });

        // Microservice-to-microservice call: the Authors service asks the Books service
        // for the books of this author.
        authors.MapGet("/{id}/books", async (string id, AuthorService service, CancellationToken ct) =>
            await service.GetBooksAsync(id, ct) is { } books
                ? Results.Content(books, "application/json")
                : Results.NotFound());

        authors.MapPost("/", async (AuthorRequest request, AuthorService service, CancellationToken ct) =>
        {
            try
            {
                var author = await service.CreateAsync(request, ct);
                return Results.Created($"/authors/{author.Id}", author);
            }
            catch (AuthorValidationException e)
            {
                return Results.ValidationProblem(e.Errors);
            }
        });

        authors.MapPut("/{id}", async (string id, AuthorRequest request, AuthorService service, CancellationToken ct) =>
        {
            try
            {
                var author = await service.UpdateAsync(id, request, ct);
                return author is null ? Results.NotFound() : Results.Ok(author);
            }
            catch (AuthorValidationException e)
            {
                return Results.ValidationProblem(e.Errors);
            }
        });

        authors.MapDelete("/{id}", async (string id, AuthorService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());
    }
}
