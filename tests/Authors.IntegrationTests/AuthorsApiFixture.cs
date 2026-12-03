using System.Net;
using System.Text;
using Authors.Api;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.DynamoDb;
using Testcontainers.Redis;

namespace Authors.IntegrationTests;

/// <summary>
/// Starts real dependencies in Docker (DynamoDB Local and Valkey), then the Authors API
/// in memory, configured to use them. The Books service is replaced by
/// <see cref="FakeBooksService"/>, which answers the real HTTP requests Authors sends to it.
/// </summary>
public sealed class AuthorsApiFixture : IAsyncLifetime
{
    private readonly DynamoDbContainer _dynamo = new DynamoDbBuilder("amazon/dynamodb-local:2.6.1").Build();

    private readonly RedisContainer _cache = new RedisBuilder("valkey/valkey:8.1-alpine").Build();

    private WebApplicationFactory<Program>? _factory;

    public HttpClient Client { get; private set; } = null!;

    public FakeBooksService Books { get; } = new();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_dynamo.StartAsync(), _cache.StartAsync());

        // Program reads these before the host is built, so environment variables are the
        // reliable way to pass them.
        Environment.SetEnvironmentVariable("Dynamo__ServiceUrl", _dynamo.GetConnectionString());
        Environment.SetEnvironmentVariable("Dynamo__CreateTableIfMissing", "true");
        Environment.SetEnvironmentVariable("Dynamo__AuthorsTable", "AuthorsTest");
        Environment.SetEnvironmentVariable("Cache__ConnectionString", _cache.GetConnectionString());
        Environment.SetEnvironmentVariable("Services__BooksUrl", FakeBooksService.BaseUrl);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.AddHttpClient<IBooksClient, BooksClient>().ConfigurePrimaryHttpMessageHandler(() => Books)));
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

/// <summary>
/// Plays the Books service at http://books.test/: records every request it receives and
/// answers with a fixed JSON list.
/// </summary>
public sealed class FakeBooksService : HttpMessageHandler
{
    public const string BaseUrl = "http://books.test/";
    public const string Response = """[{"id":"1","title":"Baltagul","author":"Mihail Sadoveanu","year":1930,"genre":"Novel"}]""";

    public List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request.RequestUri!);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Response, Encoding.UTF8, "application/json"),
        });
    }

    // HttpClientFactory recycles handlers; this one is shared by all tests, so it must stay usable.
    protected override void Dispose(bool disposing) { }
}

[CollectionDefinition(Name)]
public sealed class AuthorsApiCollection : ICollectionFixture<AuthorsApiFixture>
{
    public const string Name = "Authors API";
}
