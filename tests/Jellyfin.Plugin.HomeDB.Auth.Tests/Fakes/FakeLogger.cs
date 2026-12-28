using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeDB.Auth.Tests.Fakes
{
    //Logger que guarda los mensajes para poder comprobarlos
    public sealed class FakeLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new List<(LogLevel Level, string Message)>();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, $"{formatter(state, exception)} {exception}"));
        }
    }
}
