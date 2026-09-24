namespace EftUnlock.Api;

// RFC Problem Details fields plus a stable machine-readable extension.
public sealed record PublicApiProblem(string Type, string Title, int Status, string Code);

public static class ApiErrors
{
    public static PublicApiProblem Create(int status, string code, string title) => new("about:blank", title, status, code);
    public static IResult Problem(int status, string code, string title) =>
        Results.Json(Create(status, code, title), statusCode: status, contentType: "application/problem+json");

    public static void UsePublicErrors(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            try { await next(context); }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Exception error) when (!context.Response.HasStarted)
            {
                var badRequest = error is BadHttpRequestException;
                var tooLarge = error is BadHttpRequestException { StatusCode: 413 };
                app.Logger.LogError("Public request {TraceId} failed with {ErrorType}", context.TraceIdentifier, error.GetType().Name);
                context.Response.Clear();
                await Problem(tooLarge ? 413 : badRequest ? 400 : 500,
                    tooLarge ? "request_body_too_large" : badRequest ? "invalid_request" : "internal_error",
                    tooLarge ? "Request body is too large" : badRequest ? "Invalid request" : "An unexpected error occurred").ExecuteAsync(context);
            }
        });
        app.UseStatusCodePages(async status =>
        {
            var code = status.HttpContext.Response.StatusCode;
            await Problem(code, code == 404 ? "route_not_found" : code == 405 ? "method_not_allowed" : "request_failed",
                code == 404 ? "Route not found" : code == 405 ? "Method not allowed" : "Request failed").ExecuteAsync(status.HttpContext);
        });
    }
}
