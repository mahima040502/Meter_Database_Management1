using MDMS.Application.QueryParameters;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.RequestHandling;

public sealed class ApiExceptionHandler(IProblemDetailsService problems, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var validation = exception as QueryValidationException;
        context.Response.StatusCode = validation is null ? 500 : 400;
        if (validation is null)
            logger.LogError("Request {TraceId} failed with {ExceptionType}.", context.TraceIdentifier, exception.GetType().Name);
        return await problems.TryWriteAsync(new()
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = context.Response.StatusCode,
                Title = validation is null ? "Unable to complete the request." : "Invalid query.",
                Detail = validation?.Message
            }
        });
    }
}
