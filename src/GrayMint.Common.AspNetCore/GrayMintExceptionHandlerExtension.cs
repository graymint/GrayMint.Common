using System.Net;
using System.Net.Mime;
using System.Security.Authentication;
using GrayMint.Common.ApiClients;
using GrayMint.Common.Exceptions;
using Microsoft.Extensions.Options;

namespace GrayMint.Common.AspNetCore;

public static class GrayMintExceptionHandlerExtension
{
    public class GrayMintExceptionMiddleware(
        RequestDelegate next,
        IOptions<GrayMintExceptionHandlerOptions> appExceptionOptions,
        ILogger<GrayMintExceptionMiddleware> logger)
    {
        public async Task Invoke(HttpContext context)
        {
            try
            {
                await next.Invoke(context);
            }
            // a request aborted, its response started or not: its caller left (or the server's stop cut it off), no fault of
            // the code's, and no one reads an answer, so it gets none, as ASP.NET Core's own exception handler does (499)
            catch (Exception ex) when (IsAborted(context, ex))
            {
                if (!context.Response.HasStarted)
                    context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;

                logger.Log(LogLevel.Information, ex, "The request was aborted before its answer: {Message}", ex.Message);
            }
            // a started response can't take a status any more, so the server logs the exception and aborts it. The exception
            // is logged with its status set, before its answer is written, which a caller that leaves meanwhile can break.
            catch (ApiException ex) when (!context.Response.HasStarted)
            {
                var apiError = ex.ToApiError();
                apiError = ApplyRootNamespace(apiError, appExceptionOptions.Value.RootNamespace);

                var errorJson = apiError.ToJson();
                context.Response.ContentType = MediaTypeNames.Application.Json;
                context.Response.StatusCode = ex.StatusCode;
                logger.Log(GetLogLevel(ex.StatusCode), ex, "{Message}. ErrorInfo: {ErrorInfo}", ex.Message, errorJson);

                await context.Response.WriteAsync(errorJson);
            }
            catch (Exception ex) when (!context.Response.HasStarted)
            {
                var statusCode = GetStatusCode(ex);
                var apiError = ex.ToApiError();
                apiError = ApplyRootNamespace(apiError, appExceptionOptions.Value.RootNamespace);

                var errorJson = apiError.ToJson();
                context.Response.ContentType = MediaTypeNames.Application.Json;
                context.Response.StatusCode = statusCode ?? (int)HttpStatusCode.BadRequest;
                logger.Log(GetLogLevel(statusCode), ex, "{Message}. ErrorInfo: {ErrorInfo}", ex.Message, errorJson);

                await context.Response.WriteAsync(errorJson);
            }
        }

        // the request aborted, and the exception what the abort causes: a cancellation, or a stream that broke. Kestrel tells
        // the abort on the thread pool, so a stream's failure can come first: it is then answered and logged as any other
        // exception, as by ASP.NET Core's own handler
        private static bool IsAborted(HttpContext context, Exception ex)
        {
            return ex is OperationCanceledException or IOException && context.RequestAborted.IsCancellationRequested;
        }

        // null for an exception the app doesn't name a status for, which answers 400
        private static int? GetStatusCode(Exception ex)
        {
            // a request the server refused to read, as the caller sent it (its body cut short, too slow or too large)
            if (ex is BadHttpRequestException badRequest) return badRequest.StatusCode;
            if (NotExistsException.Is(ex)) return (int)HttpStatusCode.NotFound;
            if (AlreadyExistsException.Is(ex)) return (int)HttpStatusCode.Conflict;
            if (ex is UnauthorizedAccessException || ex.InnerException is UnauthorizedAccessException)
                return (int)HttpStatusCode.Forbidden;
            if (ex is AuthenticationException || ex.InnerException is AuthenticationException)
                return (int)HttpStatusCode.Unauthorized;
            return ex.Data["HttpStatusCode"] is int statusCode ? statusCode : null;
        }

        // a client's error the app names (not found, unauthorized, a status it set) is routine; any other may be a bug
        private static LogLevel GetLogLevel(int? statusCode)
        {
            return statusCode is >= 400 and < 500 ? LogLevel.Information : LogLevel.Error;
        }

        // ApiError properties are init-only, so the RootNamespace rewrite produces a new instance.
        private static ApiError ApplyRootNamespace(ApiError apiError, string? rootNamespace)
        {
            if (string.IsNullOrEmpty(rootNamespace))
                return apiError;

            return new ApiError
            {
                TypeName = apiError.TypeName,
                TypeFullName = apiError.TypeFullName?.Replace(nameof(GrayMint), rootNamespace),
                Message = apiError.Message,
                InnerMessage = apiError.InnerMessage,
                Data = apiError.Data
            };
        }
    }

    public static IApplicationBuilder UseGrayMintExceptionHandler(this IApplicationBuilder app,
        GrayMintExceptionHandlerOptions? appExceptionOptions = null)
    {
        appExceptionOptions ??= new GrayMintExceptionHandlerOptions();
        app.UseMiddleware<GrayMintExceptionMiddleware>(Options.Create(appExceptionOptions));
        return app;
    }
}