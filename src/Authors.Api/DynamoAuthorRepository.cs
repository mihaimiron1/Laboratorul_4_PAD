using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace Authors.Api;

/// <summary>Authors table in DynamoDB. Partition key: Id.</summary>
public sealed class DynamoAuthorRepository(IAmazonDynamoDB dynamo, string tableName) : IAuthorRepository
{
    public async Task<Author?> GetAsync(string id, CancellationToken ct = default)
    {
        var response = await dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = tableName,
            Key = new() { ["Id"] = new AttributeValue { S = id } },
            ConsistentRead = true,
        }, ct);
        return response.Item is { Count: > 0 } item ? FromItem(item) : null;
    }

    /// <summary>All authors, optionally only those whose name contains the given text (ignoring case).</summary>
    public async Task<IReadOnlyList<Author>> ListAsync(string? name, CancellationToken ct = default)
    {
        var request = new ScanRequest { TableName = tableName };
        if (!string.IsNullOrWhiteSpace(name))
        {
            request.FilterExpression = "contains(NameLower, :name)";
            request.ExpressionAttributeValues = new() { [":name"] = new AttributeValue { S = name.Trim().ToLowerInvariant() } };
        }

        var authors = new List<Author>();
        do
        {
            var response = await dynamo.ScanAsync(request, ct);
            authors.AddRange(response.Items.Select(FromItem));
            request.ExclusiveStartKey = response.LastEvaluatedKey;
        } while (request.ExclusiveStartKey is { Count: > 0 });

        return authors.OrderBy(a => a.Name).ToList();
    }

    public Task PutAsync(Author author, CancellationToken ct = default)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["Id"] = new() { S = author.Id },
            ["Name"] = new() { S = author.Name },
            ["NameLower"] = new() { S = author.Name.ToLowerInvariant() },
        };
        if (!string.IsNullOrWhiteSpace(author.Country))
            item["Country"] = new() { S = author.Country };
        if (author.BirthYear is not null)
            item["BirthYear"] = new() { N = author.BirthYear.Value.ToString() };

        return dynamo.PutItemAsync(new PutItemRequest { TableName = tableName, Item = item }, ct);
    }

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

    private static Author FromItem(Dictionary<string, AttributeValue> item) => new(
        item["Id"].S,
        item["Name"].S,
        item.TryGetValue("Country", out var country) ? country.S : null,
        item.TryGetValue("BirthYear", out var year) ? int.Parse(year.N) : null);
}
