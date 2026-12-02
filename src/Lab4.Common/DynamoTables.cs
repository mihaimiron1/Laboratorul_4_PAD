using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace Lab4.Common;

public static class DynamoTables
{
    /// <summary>
    /// Creates a table with a string partition key "Id" if it does not exist.
    /// Used locally and in tests only; in AWS the tables are created by the infrastructure code.
    /// </summary>
    public static async Task EnsureTableAsync(IAmazonDynamoDB dynamo, string tableName, CancellationToken ct = default)
    {
        try
        {
            await dynamo.DescribeTableAsync(tableName, ct);
            return;
        }
        catch (ResourceNotFoundException)
        {
        }

        try
        {
            await dynamo.CreateTableAsync(new CreateTableRequest
            {
                TableName = tableName,
                BillingMode = BillingMode.PAY_PER_REQUEST,
                AttributeDefinitions = [new AttributeDefinition("Id", ScalarAttributeType.S)],
                KeySchema = [new KeySchemaElement("Id", KeyType.HASH)],
            }, ct);
        }
        catch (ResourceInUseException)
        {
            // Another instance created it at the same time.
        }
    }
}
