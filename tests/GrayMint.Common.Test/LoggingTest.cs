using System.Collections.Concurrent;
using System.Net.Sockets;
using GrayMint.Common.AspNetCore;
using GrayMint.Common.AspNetCore.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GrayMint.Common.Test;

[TestClass]
public class LoggingTest : TestBase
{
    [TestMethod]
    public async Task ExceptionMiddleware_logs_a_named_client_error_as_information_and_any_other_as_error()
    {
        await AssertMiddleware(new KeyNotFoundException(), 404, LogLevel.Information);
        await AssertMiddleware(new UnauthorizedAccessException(), 403, LogLevel.Information);
        await AssertMiddleware(new NotSupportedException { Data = { ["HttpStatusCode"] = 400 } }, 400, LogLevel.Information);
        await AssertMiddleware(new ArgumentException("A bug."), 400, LogLevel.Error);
        await AssertMiddleware(new Exception { Data = { ["HttpStatusCode"] = 503 } }, 503, LogLevel.Error);
    }

    [TestMethod]
    public async Task ExceptionMiddleware_rethrows_once_the_response_has_started()
    {
        // a fault of the code's, and a connection its caller reset before Kestrel told the request's abort: neither is
        // swallowed, as the response would then end as if it were whole
        await AssertRethrown(new InvalidOperationException("Late."));
        await AssertRethrown(new ConnectionResetException("Connection reset by peer"));
    }

    [TestMethod]
    public async Task ExceptionMiddleware_answers_an_aborted_request_nothing_and_logs_it_as_information()
    {
        await AssertAborted(new OperationCanceledException(), isStarted: false);
        await AssertAborted(new IOException("The client reset the request stream."), isStarted: false);
        await AssertAborted(new TaskCanceledException(), isStarted: true);

        // a cancellation or a stream of the code's own, the request not aborted, is an error
        await AssertMiddleware(new OperationCanceledException(), 400, LogLevel.Error);
        await AssertMiddleware(new IOException("A disk failed."), 400, LogLevel.Error);
    }

    [TestMethod]
    public async Task ExceptionMiddleware_logs_the_exception_before_its_answer_breaks()
    {
        var context = new DefaultHttpContext { Response = { Body = new BrokenStream() } };
        var logger = new CapturingLogger();
        var fault = new ArgumentException("A bug.");
        var middleware = new GrayMintExceptionHandlerExtension.GrayMintExceptionMiddleware(
            _ => throw fault, Options.Create(new GrayMintExceptionHandlerOptions()), logger);

        await Assert.ThrowsAsync<IOException>(() => middleware.Invoke(context));
        Assert.AreEqual(LogLevel.Error, logger.Level);
        Assert.AreSame(fault, logger.Exception);
    }

    [TestMethod]
    public async Task ExceptionMiddleware_answers_a_request_the_server_refused_to_read_with_its_status()
    {
        await AssertMiddleware(new BadHttpRequestException("Unexpected end of request content.", 400), 400, LogLevel.Information);
        await AssertMiddleware(new BadHttpRequestException("Reading the request body timed out.", 408), 408, LogLevel.Information);
        await AssertMiddleware(new BadHttpRequestException("Request body too large.", 413), 413, LogLevel.Information);
    }

    [TestMethod]
    public async Task ExceptionMiddleware_logs_a_caller_that_drops_its_request_s_body_on_Kestrel_as_information()
    {
        var logs = new ServerLogs();
        var reading = new TaskCompletionSource();
        var answered = new TaskCompletionSource();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        builder.Logging.AddProvider(logs);
        await using var app = builder.Build();
        app.Use(async (context, next) => {
            try {
                await next(context);
            }
            finally {
                answered.TrySetResult();
            }
        });
        app.UseGrayMintExceptionHandler();
        app.MapPost("/read", async (HttpContext context) => {
            var read = new StreamReader(context.Request.Body).ReadToEndAsync();
            reading.TrySetResult();
            return await read;
        });
        await app.StartAsync(TestCt);
        var address = new Uri(app.Urls.First());

        // a body of 1,000 bytes promised, 10 sent, and the connection closed while the endpoint reads it (closed at once,
        // Kestrel would never start the request)
        using (var client = new TcpClient()) {
            await client.ConnectAsync(address.Host, address.Port, TestCt);
            await client.GetStream().WriteAsync(
                "POST /read HTTP/1.1\r\nHost: test\r\nContent-Length: 1000\r\n\r\n0123456789"u8.ToArray(), TestCt);
            await reading.Task.WaitAsync(TimeSpan.FromSeconds(30), TestCt);
        }

        await answered.Task.WaitAsync(TimeSpan.FromSeconds(30), TestCt);
        await app.StopAsync(TestCt);

        // the handler's one log, and no error of the server's, Kestrel's own included
        var handlerCategory = typeof(GrayMintExceptionHandlerExtension).FullName ?? "";
        var log = logs.Entries.Single(x => x.Category.StartsWith(handlerCategory, StringComparison.Ordinal));
        Assert.IsInstanceOfType<IOException>(log.Exception);
        Assert.AreEqual(LogLevel.Information, log.Level);
        Assert.IsEmpty(logs.Entries.Where(x => x.Level >= LogLevel.Error), "an error was logged");
    }

    [TestMethod]
    public async Task JobService_logs_a_failed_job()
    {
        var logger = new CapturingLogger();
        await using var serviceProvider = new ServiceCollection()
            .AddLogging(builder => builder.AddProvider(new CapturingLoggerProvider(logger)))
            .AddScoped<FailingJob>()
            .AddGrayMintJob<FailingJob>(new GrayMintJobOptions { ExecuteOnShutdown = true })
            .BuildServiceProvider();

        // the job runs once at the stop
        var jobService = serviceProvider.GetRequiredService<IHostedService>();
        await jobService.StartAsync(TestCt);
        await jobService.StopAsync(TestCt);

        Assert.AreEqual(LogLevel.Error, logger.Level);
        Assert.AreEqual($"{typeof(LoggingTest).FullName}.{nameof(FailingJob)}", logger.CategoryName);
    }

    // the status the middleware answers for the exception, and the level it logs it at
    private static async Task AssertMiddleware(Exception exception, int statusCode, LogLevel logLevel)
    {
        var context = new DefaultHttpContext();
        var logger = new CapturingLogger(() => context.Response.StatusCode);
        var middleware = new GrayMintExceptionHandlerExtension.GrayMintExceptionMiddleware(
            _ => throw exception, Options.Create(new GrayMintExceptionHandlerOptions()), logger);

        await middleware.Invoke(context);
        Assert.AreEqual(statusCode, context.Response.StatusCode, exception.GetType().Name);
        Assert.AreEqual(logLevel, logger.Level, exception.GetType().Name);
        Assert.AreEqual(statusCode, logger.StatusAtLog, $"{exception.GetType().Name}: the status a log reads");
    }

    // an exception after the response started: rethrown, and not logged here
    private static async Task AssertRethrown(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        var logger = new CapturingLogger();
        var middleware = new GrayMintExceptionHandlerExtension.GrayMintExceptionMiddleware(
            _ => throw exception, Options.Create(new GrayMintExceptionHandlerOptions()), logger);

        var ex = await Assert.ThrowsAsync<Exception>(() => middleware.Invoke(context));
        Assert.AreSame(exception, ex);
        Assert.IsNull(logger.Level, exception.GetType().Name);
    }

    // an aborted request's exception: 499 where its response had not started, nothing written, logged as information
    private static async Task AssertAborted(Exception exception, bool isStarted)
    {
        using var abort = new CancellationTokenSource();
        await abort.CancelAsync();
        var context = new DefaultHttpContext { RequestAborted = abort.Token };
        if (isStarted)
            context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());

        var body = new MemoryStream();
        context.Response.Body = body;
        var logger = new CapturingLogger();
        var middleware = new GrayMintExceptionHandlerExtension.GrayMintExceptionMiddleware(
            _ => throw exception, Options.Create(new GrayMintExceptionHandlerOptions()), logger);

        await middleware.Invoke(context);
        Assert.AreEqual(isStarted ? 200 : 499, context.Response.StatusCode, exception.GetType().Name);
        Assert.AreEqual(0, body.Length, exception.GetType().Name);
        Assert.AreEqual(LogLevel.Information, logger.Level, exception.GetType().Name);
    }

    private sealed class FailingJob : IGrayMintJob
    {
        public ValueTask RunJob(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The job failed.");
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    // a response body its caller broke
    private sealed class BrokenStream : MemoryStream
    {
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            throw new IOException("The caller left.");

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("The caller left.");
    }

    // what the server logs, each log's category, level and exception
    private sealed class ServerLogs : ILoggerProvider
    {
        public ConcurrentQueue<ServerLog> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new ServerLogger(Entries, categoryName);

        public void Dispose() { }
    }

    private sealed record ServerLog(string Category, LogLevel Level, Exception? Exception);

    private sealed class ServerLogger(ConcurrentQueue<ServerLog> entries, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            entries.Enqueue(new ServerLog(category, logLevel, exception));
        }
    }

    private sealed class CapturingLoggerProvider(CapturingLogger logger) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CategoryLogger(logger, categoryName);
        public void Dispose() { }
    }

    private sealed class CategoryLogger(CapturingLogger logger, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            logger.CategoryName = categoryName;
            logger.Log(logLevel, eventId, state, exception, formatter);
        }
    }

    // the last log's level and exception, and the response's status as the log read it
    private sealed class CapturingLogger(Func<int>? status = null)
        : ILogger<GrayMintExceptionHandlerExtension.GrayMintExceptionMiddleware>
    {
        public LogLevel? Level { get; private set; }
        public Exception? Exception { get; private set; }
        public int? StatusAtLog { get; private set; }
        public string? CategoryName { get; set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Level = logLevel;
            Exception = exception;
            StatusAtLog = status?.Invoke();
        }
    }
}
