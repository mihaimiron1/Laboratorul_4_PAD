using Amazon.DynamoDBv2;
using Authors.Api;
using Lab4.Common;

var builder = WebApplication.CreateBuilder(args);
builder.AddLab4Defaults("authors");

var tableName = builder.Configuration["Dynamo:AuthorsTable"] ?? "Authors";
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IAuthorRepository>(sp =>
    new DynamoAuthorRepository(sp.GetRequiredService<IAmazonDynamoDB>(), tableName));
builder.Services.AddScoped<AuthorService>();

// Address of the Books service (through the gateway or load balancer).
var booksUrl = builder.Configuration["Services:BooksUrl"] ?? "http://localhost:5001/";
builder.Services.AddHttpClient<IBooksClient, BooksClient>(c => c.BaseAddress = new Uri(booksUrl.TrimEnd('/') + "/"));

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Dynamo:CreateTableIfMissing"))
    await DynamoTables.EnsureTableAsync(app.Services.GetRequiredService<IAmazonDynamoDB>(), tableName);

app.UseLab4Defaults();
app.MapAuthorEndpoints();
app.Run();

/// <summary>Visible to the integration tests (WebApplicationFactory).</summary>
public partial class Program;
