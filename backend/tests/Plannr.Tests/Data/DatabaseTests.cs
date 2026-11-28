using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data;
using Plannr.Data.Entities;

namespace Plannr.Tests.Data;

/// <summary>S1: the database class against real MySQL (plannr_test).</summary>
[Trait("Category", TestDatabase.Category)]
[Collection(TestDatabase.Collection)]
public sealed class DatabaseTests
{
    [Fact]
    public async Task AUser_IsSavedAndReadBack_WithTheirDisplayName()
    {
        await using var services = await TestDatabase.ServicesAsync();
        var id = Guid.NewGuid().ToString();

        await using (var scope = services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PlannrDbContext>();
            context.Users.Add(new PlannrUser { Id = id, UserName = $"{id}@example.test", Email = $"{id}@example.test", DisplayName = "Sam" });
            await context.SaveChangesAsync();
        }

        // A second scope, so the user comes back from MySQL, not from the first context's memory.
        await using (var scope = services.CreateAsyncScope())
        {
            var saved = await scope.ServiceProvider.GetRequiredService<PlannrDbContext>().Users.SingleAsync(u => u.Id == id);

            Assert.Equal("Sam", saved.DisplayName);
        }
    }
}
