using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Runtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Lab4.Common;

/// <summary>
/// Wiring shared by every microservice: DynamoDB client, distributed cache,
/// X-Instance-Id header and the /health and /instance endpoints.
///
/// Configuration keys (environment variables use "__" instead of ":"):
///   Dynamo:ServiceUrl        local DynamoDB endpoint (empty in AWS: the real service is used)
///   Cache:ConnectionString   Valkey/Redis endpoint, e.g. "localhost:6379" or "host:6379,ssl=true"
///                            (empty: in-memory cache, per instance)
///   AWS_REGION               AWS region (default eu-central-1)
/// </summary>
public static class ServiceDefaults
{
    public static WebApplicationBuilder AddLab4Defaults(this WebApplicationBuilder builder, string serviceName)
    {
        var config = builder.Configuration;
        builder.Services.AddSingleton(new ServiceName(serviceName));

        builder.Services.AddSingleton<IAmazonDynamoDB>(_ => CreateDynamoClient(config));

        var cacheConnection = config["Cache:ConnectionString"];
        if (string.IsNullOrWhiteSpace(cacheConnection))
        {
            builder.Services.AddDistributedMemoryCache();
        }
        else
        {
            builder.Services.AddStackExchangeRedisCache(o =>
            {
                o.Configuration = cacheConnection;
                o.InstanceName = $"{serviceName}:";
            });
        }
        builder.Services.AddSingleton<JsonCache>();
        builder.Services.AddProblemDetails();
        return builder;
    }

    public static WebApplication UseLab4Defaults(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Instance-Id"] = InstanceInfo.Id;
            await next();
        });

        var service = app.Services.GetRequiredService<ServiceName>().Value;
        app.MapGet("/health", () => Results.Ok(new { status = "ok", service }));
        app.MapGet("/instance", () => Results.Ok(new
        {
            service,
            instanceId = InstanceInfo.Id,
            startedAt = InstanceInfo.StartedAt,
        }));
        return app;
    }

    private static AmazonDynamoDBClient CreateDynamoClient(IConfiguration config)
    {
        var serviceUrl = config["Dynamo:ServiceUrl"];
        var region = config["AWS_REGION"] ?? "eu-central-1";

        if (string.IsNullOrWhiteSpace(serviceUrl))
        {
            // In AWS the container gets credentials from its IAM task role.
            return new AmazonDynamoDBClient(RegionEndpoint.GetBySystemName(region));
        }

        // DynamoDB Local accepts any credentials.
        return new AmazonDynamoDBClient(
            new BasicAWSCredentials("local", "local"),
            new AmazonDynamoDBConfig { ServiceURL = serviceUrl, AuthenticationRegion = region });
    }
}

public sealed record ServiceName(string Value);
