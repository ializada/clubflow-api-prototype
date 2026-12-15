using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClubFlow.Api.Data;

internal static class SqliteWriteTransaction
{
    public static async Task<SqliteTransaction> BeginAsync(
        this ClubFlowDbContext database, CancellationToken cancellationToken)
    {
        await database.Database.OpenConnectionAsync(cancellationToken);
        var transaction = ((SqliteConnection)database.Database.GetDbConnection()).BeginTransaction(deferred: false);
        try
        {
            await database.Database.UseTransactionAsync(transaction, cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
