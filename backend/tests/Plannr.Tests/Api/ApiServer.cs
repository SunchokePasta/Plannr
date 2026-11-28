using Plannr.Services.Diagnostics;
using Plannr.Tests.Data;

namespace Plannr.Tests.Api;

/// <summary>
/// One real server for a whole test class, on plannr_test. Program.cs
/// configures ErrorReference, so classes using it are in the ErrorReference
/// collection.
/// </summary>
public sealed class ApiServer : IAsyncLifetime
{
    public PlannrApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync() => Factory = new PlannrApiFactory(await TestDatabase.ConnectionStringAsync());

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        ErrorReference.Reset();
    }
}
