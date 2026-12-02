using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.DynamoDb;
using Testcontainers.Redis;

namespace Books.IntegrationTests;

/// <summary>
/// Starts real dependencies in Docker (DynamoDB Local and Valkey), then the Books API
/// in memory, configured to use them. Shared by all integration tests.
/// </summary>
public sealed class BooksApiFixture : IAsyncLifetime
{
    private readonly DynamoDbContainer _dynamo = new DynamoDbBuilder("amazon/dynamodb-local:2.6.1").Build();

    private readonly RedisContainer _cache = new RedisBuilder("valkey/valkey:8.1-alpine").Build();

    private WebApplicationFactory<Program>? _factory;

    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_dynamo.StartAsync(), _cache.StartAsync());

        // Program reads these before the host is built, so environment variables are the
        // reliable way to pass them.
        Environment.SetEnvironmentVariable("Dynamo__ServiceUrl", _dynamo.GetConnectionString());
        Environment.SetEnvironmentVariable("Dynamo__CreateTableIfMissing", "true");
        Environment.SetEnvironmentVariable("Dynamo__BooksTable", "BooksTest");
        Environment.SetEnvironmentVariable("Cache__ConnectionString", _cache.GetConnectionString());

        _factory = new WebApplicationFactory<Program>();
        Client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        if (_factory is not null)
            await _factory.DisposeAsync();
        await _dynamo.DisposeAsync();
        await _cache.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class BooksApiCollection : ICollectionFixture<BooksApiFixture>
{
    public const string Name = "Books API";
}
