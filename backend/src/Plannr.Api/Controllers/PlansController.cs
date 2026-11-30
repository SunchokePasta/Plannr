using Microsoft.AspNetCore.Mvc;
using Plannr.Api.Accounts;
using Plannr.Api.Contracts;
using Plannr.Api.Models;
using Plannr.Api.Services;
using Plannr.Data.Entities;

namespace Plannr.Api.Controllers;

/// <summary>
/// Plans (§13 ②-④, R4): a card sent to a group for a date, members' yes or
/// no, the organiser's confirm or cancel. Only members of the plan's group
/// see it; to anyone else it's a 404, as a missing one is.
/// </summary>
[ApiController]
[Route("api/v1")]
public sealed class PlansController(PlanService plans) : ControllerBase
{
    private readonly PlanService _plans = plans;

    /// <summary>Sends one of your cards to a group you're in, for a date. You're its organiser, and count as going.</summary>
    [HttpPost("plans")]
    [ProducesResponseType<PlanDetailsResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<CreatedResult> SendPlanAsync(CreatePlanRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var plan = await _plans.SendPlanAsync(userId, request.CardId, request.GroupId, request.StartsAt!.Value, request.StartTimeKnown, request.RespondBy, cancellationToken);
        return Created($"/api/v1/plans/{plan.Id}", PlanDetailsResponse.From(plan, userId));
    }

    /// <summary>A group's plans, newest first.</summary>
    [HttpGet("groups/{groupId:long}/plans")]
    [ProducesResponseType<IReadOnlyList<PlanSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<PlanSummaryResponse>> GetGroupPlansAsync(long groupId, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        return (await _plans.GetGroupPlansAsync(groupId, userId, cancellationToken)).Select(p => PlanSummaryResponse.From(p, userId)).ToList();
    }

    /// <summary>One plan with its card. Only the organiser sees who said no and who hasn't answered.</summary>
    [HttpGet("plans/{planId:long}")]
    [ProducesResponseType<PlanDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<PlanDetailsResponse> GetPlanAsync(long planId, CancellationToken cancellationToken) =>
        PlanDetailsResponse.From(await _plans.GetPlanAsync(planId, User.GetUserId(), cancellationToken), User.GetUserId());

    /// <summary>Your yes or no, changeable until the plan is confirmed or cancelled.</summary>
    [HttpPut("plans/{planId:long}/response")]
    [ProducesResponseType<PlanDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<PlanDetailsResponse> AnswerPlanAsync(long planId, AnswerPlanRequest request, CancellationToken cancellationToken) =>
        PlanDetailsResponse.From(await _plans.AnswerPlanAsync(planId, User.GetUserId(), request.Answer!.Value, cancellationToken), User.GetUserId());

    /// <summary>The organiser fixes the date; answers close. Safe to repeat.</summary>
    [HttpPost("plans/{planId:long}/confirm")]
    [ProducesResponseType<PlanDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public async Task<PlanDetailsResponse> ConfirmPlanAsync(long planId, CancellationToken cancellationToken) =>
        PlanDetailsResponse.From(await _plans.SetPlanStatusAsync(planId, User.GetUserId(), PlanStatus.Confirmed, cancellationToken), User.GetUserId());

    /// <summary>The organiser calls it off, open or confirmed. Safe to repeat.</summary>
    [HttpPost("plans/{planId:long}/cancel")]
    [ProducesResponseType<PlanDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<PlanDetailsResponse> CancelPlanAsync(long planId, CancellationToken cancellationToken) =>
        PlanDetailsResponse.From(await _plans.SetPlanStatusAsync(planId, User.GetUserId(), PlanStatus.Cancelled, cancellationToken), User.GetUserId());
}
