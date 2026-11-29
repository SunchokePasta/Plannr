using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Plannr.Api.Hubs;

/// <summary>
/// Tells SignalR which claim holds the user's id, so Clients.User(id) reaches
/// all of that user's connections: the access token's "sub", the same claim
/// the endpoints use (S4).
/// </summary>
internal sealed class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
}
