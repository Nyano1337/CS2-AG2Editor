using Microsoft.Extensions.Logging;

namespace AG2.Preview;

internal sealed class PreviewLogger(string path) : ILogger
{
    private readonly object gate = new();
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => level >= LogLevel.Information;
    public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(level)) return;
        lock (gate)
            try { File.AppendAllText(path, $"[{level}] {formatter(state, exception)} {exception}\n"); } catch (IOException) { }
    }
}
