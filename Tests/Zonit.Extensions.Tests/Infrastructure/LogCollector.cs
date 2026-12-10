using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Zonit.Extensions.Tests.Infrastructure;

/// <summary>An <see cref="ILoggerProvider"/> that keeps every entry, at every level, for assertions.</summary>
internal sealed class LogCollector : ILoggerProvider
{
    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    /// <summary>Registers this provider, with no minimum level, in <paramref name="services"/>.</summary>
    public LogCollector AddTo(IServiceCollection services)
    {
        services.AddLogging(logging => logging.AddFilter<LogCollector>(category: null, LogLevel.Trace));
        services.AddSingleton<ILoggerProvider>(this);
        return this;
    }

    public IReadOnlyList<LogEntry> WithEventId(int id) => [.. Entries.Where(e => e.EventId.Id == id)];

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Logger(LogCollector owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => owner.Entries.Enqueue(new LogEntry(category, logLevel, eventId, formatter(state, exception), exception));
    }
}

internal sealed record LogEntry(string Category, LogLevel Level, EventId EventId, string Message, Exception? Exception);
