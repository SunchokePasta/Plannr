using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Api.Middleware;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Tests.Data;

namespace Plannr.Tests.Api;

/// <summary>S5.3: a real "duplicate entry" from MySQL (its exception can't be made by hand) answers 409.</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class DuplicateEntryTests
{
    [Fact]
    public async Task AUniqueIndexRefusingASave_Is409()
    {
        await using var services = await TestDatabase.ServicesAsync();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannrDbContext>();
        var userId = Guid.NewGuid().ToString();
        db.Users.Add(new PlannrUser { Id = userId, UserName = $"{userId}@example.test", Email = $"{userId}@example.test", DisplayName = "Sam" });
        await db.SaveChangesAsync();

        // Two refresh tokens with one hash: the unique index refuses the second.
        var hash = new string('d', 64);
        db.Set<RefreshToken>().AddRange(
            new RefreshToken { UserId = userId, TokenHash = hash, CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) },
            new RefreshToken { UserId = userId, TokenHash = hash, CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) });
        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal((409, "That already exists."), ExceptionHandlingMiddleware.Describe(refused));
    }
}
