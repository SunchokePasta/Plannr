using Microsoft.AspNetCore.Mvc;

namespace Plannr.Api.Models;

/// <summary>
/// An expected failure (a wrong password, an email that's taken) answered in
/// the same <see cref="ApiErrorResponse"/> shape the error middleware uses, so
/// the app reads every failure one way. No reference: nothing was logged,
/// because nothing went wrong on the server.
/// </summary>
public static class ApiErrors
{
    public static ObjectResult Result(int status, string message) =>
        new(new ApiErrorResponse { Message = message, Status = status }) { StatusCode = status };
}
