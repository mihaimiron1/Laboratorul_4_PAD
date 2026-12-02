using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace Books.Api;

/// <summary>
/// Books table in DynamoDB. Partition key: Id.
///
/// Search uses a Scan with a filter: simple and correct, but it reads the whole table.
/// For a large dataset, a Global Secondary Index on the author (or year) and a Query
/// would read only the matching items. That optimization is left as an exercise.
/// </summary>
public sealed class DynamoBookRepository(IAmazonDynamoDB dynamo, string tableName) : IBookRepository
{
    public async Task<Book?> GetAsync(string id, CancellationToken ct = default)
    {
        var response = await dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = tableName,
            Key = new() { ["Id"] = new AttributeValue { S = id } },
            ConsistentRead = true,
        }, ct);
        return response.Item is { Count: > 0 } item ? FromItem(item) : null;
    }

    public async Task<IReadOnlyList<Book>> ListAsync(int limit, CancellationToken ct = default)
    {
        var books = await ScanAsync(null, ct);
        return books.Take(limit).ToList();
    }

    public Task<IReadOnlyList<Book>> SearchAsync(string? author, int? year, string? title, CancellationToken ct = default)
    {
        var filters = new List<string>();
        var names = new Dictionary<string, string>();
        var values = new Dictionary<string, AttributeValue>();

        if (!string.IsNullOrWhiteSpace(author))
        {
            filters.Add("contains(AuthorLower, :author)");
            values[":author"] = new AttributeValue { S = author.Trim().ToLowerInvariant() };
        }
        if (year is not null)
        {
            filters.Add("#year = :year"); // "Year" is a DynamoDB reserved word.
            names["#year"] = "Year";
            values[":year"] = new AttributeValue { N = year.Value.ToString() };
        }
        if (!string.IsNullOrWhiteSpace(title))
        {
            filters.Add("contains(TitleLower, :title)");
            values[":title"] = new AttributeValue { S = title.Trim().ToLowerInvariant() };
        }

        var request = filters.Count == 0
            ? null
            : new ScanRequest
            {
                FilterExpression = string.Join(" AND ", filters),
                ExpressionAttributeNames = names.Count > 0 ? names : null,
                ExpressionAttributeValues = values,
            };
        return ScanAsync(request, ct);
    }

    public Task PutAsync(Book book, CancellationToken ct = default) =>
        dynamo.PutItemAsync(new PutItemRequest { TableName = tableName, Item = ToItem(book) }, ct);

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        var response = await dynamo.DeleteItemAsync(new DeleteItemRequest
        {
            TableName = tableName,
            Key = new() { ["Id"] = new AttributeValue { S = id } },
            ReturnValues = ReturnValue.ALL_OLD,
        }, ct);
        return response.Attributes is { Count: > 0 };
    }

    private async Task<IReadOnlyList<Book>> ScanAsync(ScanRequest? request, CancellationToken ct)
    {
        request ??= new ScanRequest();
        request.TableName = tableName;

        var books = new List<Book>();
        do
        {
            var response = await dynamo.ScanAsync(request, ct);
            books.AddRange(response.Items.Select(FromItem));
            request.ExclusiveStartKey = response.LastEvaluatedKey;
        } while (request.ExclusiveStartKey is { Count: > 0 });

        return books.OrderBy(b => b.Year).ThenBy(b => b.Title).ToList();
    }

    private static Dictionary<string, AttributeValue> ToItem(Book book)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["Id"] = new() { S = book.Id },
            ["Title"] = new() { S = book.Title },
            ["TitleLower"] = new() { S = book.Title.ToLowerInvariant() },
            ["Author"] = new() { S = book.Author },
            ["AuthorLower"] = new() { S = book.Author.ToLowerInvariant() },
            ["Year"] = new() { N = book.Year.ToString() },
        };
        if (!string.IsNullOrWhiteSpace(book.Genre))
            item["Genre"] = new() { S = book.Genre };
        return item;
    }

    private static Book FromItem(Dictionary<string, AttributeValue> item) => new(
        item["Id"].S,
        item["Title"].S,
        item["Author"].S,
        int.Parse(item["Year"].N),
        item.TryGetValue("Genre", out var genre) ? genre.S : null);
}
