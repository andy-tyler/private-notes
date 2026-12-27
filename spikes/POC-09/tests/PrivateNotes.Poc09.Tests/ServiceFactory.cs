using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace PrivateNotes.Poc09.Tests;

/// <summary>Hosts the real service in-memory with a temp data directory.</summary>
public sealed class ServiceFactory : WebApplicationFactory<Program>
{
    public const string SetupToken = "poc09-test-setup-token";

    public string DataDir { get; }
    public string DbPath => Path.Combine(DataDir, "service.db");
    public string BlobDir => Path.Combine(DataDir, "blobs");
    public CaptureLoggerProvider Logs { get; } = new();

    public ServiceFactory()
    {
        DataDir = Path.Combine(Path.GetTempPath(), "pn-poc09-" + Guid.NewGuid().ToString("N"));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Pn:DataDir"] = DataDir,
                ["Pn:SetupToken"] = SetupToken,
            }));
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(Logs);
            logging.SetMinimumLevel(LogLevel.Debug);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(DataDir, recursive: true); } catch { /* best effort */ }
    }
}

/// <summary>Captures formatted log output for the no-plaintext scan.</summary>
public sealed class CaptureLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _entries = new();
    public IReadOnlyCollection<string> Entries => _entries.ToArray();

    public ILogger CreateLogger(string categoryName) => new CaptureLogger(_entries, categoryName);
    public void Dispose() { }

    private sealed class CaptureLogger(ConcurrentQueue<string> entries, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            entries.Enqueue($"{category} {logLevel}: {formatter(state, exception)} {exception}");
        }
    }
}
