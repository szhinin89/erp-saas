using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ERP.API.Tests.Support;

/// <summary>
/// <see cref="ILoggerFactory"/> de pruebas que conserva cada entrada formateada de todas las
/// categorías (sustituye a Serilog en el host de prueba) para afirmar qué se audita y que ningún
/// secreto, verificador ni token aparece en los logs.
/// </summary>
public sealed class CapturingLoggerFactory : ILoggerFactory
{
    private readonly ConcurrentQueue<string> _entries = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _entries);

    public void AddProvider(ILoggerProvider provider) { }

    public void Dispose() { }

    public string AllText() => string.Join("\n", _entries);

    private sealed class Logger(string category, ConcurrentQueue<string> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => sink.Enqueue($"{category}|{eventId.Id}|{formatter(state, exception)}|{exception}");
    }
}
