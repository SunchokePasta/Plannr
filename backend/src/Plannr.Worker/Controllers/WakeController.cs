using Microsoft.AspNetCore.Mvc;
using Plannr.Services.HandOffs;

namespace Plannr.Worker.Controllers;

/// <summary>
/// The worker's one endpoint: the API's nudge (POST /internal/wake) after it
/// saves a capture. It only wakes the job loop, which then claims the job
/// through the API. Guarded by the same shared-secret filter as the API's
/// internal endpoints (D47).
/// </summary>
[ApiController]
[Route("internal")]
[RequireSharedSecret]
public sealed class WakeController(WakeSignal signal) : ControllerBase
{
    /// <response code="204">The job loop will look for work now.</response>
    /// <response code="401">Missing or wrong shared secret.</response>
    [HttpPost("wake")]
    public IActionResult Wake()
    {
        signal.Nudge();
        return NoContent();
    }
}
