using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Plannr.Data.Entities;

namespace Plannr.Data;

/// <summary>
/// The whole database: Identity's tables (users, roles, logins, tokens) for
/// <see cref="PlannrUser"/>, plus Plannr's own. Each table's mapping is its
/// own class in Configurations/.
/// </summary>
// TODO(S2.2): the first migration, InitialCreate, once the cards (S2.1) and captures (H7.2) are
//   mapped. See docs/guides/server.md.
public sealed class PlannrDbContext(DbContextOptions<PlannrDbContext> options)
    : IdentityDbContext<PlannrUser>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Identity's tables first, so Plannr's mappings can refer to them.
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(PlannrDbContext).Assembly);
    }
}
