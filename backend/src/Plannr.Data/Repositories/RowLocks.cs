using Microsoft.EntityFrameworkCore;

namespace Plannr.Data.Repositories;

/// <summary>
/// Making changes to one card wait for each other (R4), with EF methods only.
/// Inside a transaction, an UPDATE makes MySQL lock the rows it matches until
/// the transaction ends, even when it changes nothing; a second transaction
/// updating the same row waits there.
/// </summary>
internal static class RowLocks
{
    /// <summary>
    /// Locks one of the user's cards without changing it (UpdatedAt is set to
    /// itself), so sending it as a plan and deleting it can't cross.
    /// </summary>
    /// <returns>False if the card doesn't exist or isn't theirs.</returns>
    public static async Task<bool> LockUserCardAsync(this PlannrDbContext db, long cardId, string userId, CancellationToken cancellationToken) =>
        await db.Cards.Where(c => c.Id == cardId && c.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UpdatedAt, c => c.UpdatedAt), cancellationToken) == 1;
}
