namespace Books.Api;

public static class BookEndpoints
{
    public static void MapBookEndpoints(this IEndpointRouteBuilder app)
    {
        var books = app.MapGroup("/books");

        books.MapGet("/", async (BookService service, HttpResponse response, int? limit, CancellationToken ct) =>
        {
            var result = await service.ListAsync(Math.Clamp(limit ?? 100, 1, 1000), ct);
            SetCacheHeader(response, result.FromCache);
            return Results.Ok(result.Value);
        });

        books.MapGet("/search", async (BookService service, HttpResponse response,
            string? author, int? year, string? title, CancellationToken ct) =>
        {
            var result = await service.SearchAsync(author, year, title, ct);
            SetCacheHeader(response, result.FromCache);
            return Results.Ok(result.Value);
        });

        books.MapGet("/{id}", async (string id, BookService service, HttpResponse response, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct);
            SetCacheHeader(response, result.FromCache);
            return result.Value is null ? Results.NotFound() : Results.Ok(result.Value);
        });

        books.MapPost("/", async (BookRequest request, BookService service, CancellationToken ct) =>
        {
            try
            {
                var book = await service.CreateAsync(request, ct);
                return Results.Created($"/books/{book.Id}", book);
            }
            catch (BookValidationException e)
            {
                return Results.ValidationProblem(e.Errors);
            }
        });

        books.MapPut("/{id}", async (string id, BookRequest request, BookService service, CancellationToken ct) =>
        {
            try
            {
                var book = await service.UpdateAsync(id, request, ct);
                return book is null ? Results.NotFound() : Results.Ok(book);
            }
            catch (BookValidationException e)
            {
                return Results.ValidationProblem(e.Errors);
            }
        });

        books.MapDelete("/{id}", async (string id, BookService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());
    }

    /// <summary>X-Cache: HIT when the answer came from Valkey/Redis, MISS when it came from DynamoDB.</summary>
    private static void SetCacheHeader(HttpResponse response, bool fromCache) =>
        response.Headers["X-Cache"] = fromCache ? "HIT" : "MISS";
}
