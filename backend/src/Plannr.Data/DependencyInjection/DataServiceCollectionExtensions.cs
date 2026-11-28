// PLANNED (M3): AddPlannrData: DbContext, repositories, Identity stores.
// Connects to: backend/src/Plannr.Data/PlannrDbContext.cs
// TODO(S1.2): DatabaseOptions through GetValidated, then AddDbContext with UseMySql and a fixed
//   MySQL version (not AutoDetect, so starting up never needs the database).
// TODO(S1.3): the tests' database (plannr_test, Category=Database) set up through this same
//   method, and a CI job running those tests against MySQL.
// Tracked in docs/structure.json; remove this header and the entry when it's built.
