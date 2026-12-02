using Amazon.DynamoDBv2;
using Books.Api;
using Lab4.Common;

var builder = WebApplication.CreateBuilder(args);
builder.AddLab4Defaults("books");

var tableName = builder.Configuration["Dynamo:BooksTable"] ?? "Books";
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IBookRepository>(sp =>
    new DynamoBookRepository(sp.GetRequiredService<IAmazonDynamoDB>(), tableName));
builder.Services.AddScoped<BookService>();

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Dynamo:CreateTableIfMissing"))
    await DynamoTables.EnsureTableAsync(app.Services.GetRequiredService<IAmazonDynamoDB>(), tableName);

app.UseLab4Defaults();
app.MapBookEndpoints();
app.Run();

/// <summary>Visible to the integration tests (WebApplicationFactory).</summary>
public partial class Program;
