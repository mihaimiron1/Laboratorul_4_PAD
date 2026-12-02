using Amazon.DynamoDBv2;
using Authors.Api;
using Lab4.Common;

var builder = WebApplication.CreateBuilder(args);
builder.AddLab4Defaults("authors");

var tableName = builder.Configuration["Dynamo:AuthorsTable"] ?? "Authors";
builder.Services.AddSingleton(sp => new AuthorRepository(sp.GetRequiredService<IAmazonDynamoDB>(), tableName));

// Address of the Books service (through the gateway or load balancer).
var booksUrl = builder.Configuration["Services:BooksUrl"] ?? "http://localhost:5001/";
builder.Services.AddHttpClient("books", c => c.BaseAddress = new Uri(booksUrl.TrimEnd('/') + "/"));

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Dynamo:CreateTableIfMissing"))
    await DynamoTables.EnsureTableAsync(app.Services.GetRequiredService<IAmazonDynamoDB>(), tableName);

app.UseLab4Defaults();
app.MapAuthorEndpoints();
app.Run();
