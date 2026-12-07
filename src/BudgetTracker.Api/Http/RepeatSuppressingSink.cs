using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace BudgetTracker.Api.Http;

/// <summary>
/// Stops one failure from flooding the logs. At or above <see cref="RepeatOptions.MinimumLevel"/>, the first event of a
/// kind (same source, message template, exception type and level) is written; identical events within the next
/// <see cref="RepeatOptions.WindowSeconds"/> are only counted, and when the window ends one line says how many were
/// held back. Lower levels (request lines, routine information) pass straight through.
/// </summary>
public sealed class RepeatSuppressingSink : ILogEventSink, IDisposable
{
    private const int MaxTrackedKinds = 1000;

    private static readonly MessageTemplate SummaryTemplate =
        new MessageTemplateParser().Parse("Previous message repeated {RepeatCount} more times in {WindowSeconds} s: {RepeatedTemplate}");

    private readonly ILogEventSink _inner;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _window;
    private readonly LogEventLevel _minimumLevel;
    private readonly Dictionary<Kind, Seen> _seen = [];
    private readonly Lock _gate = new();
    private readonly ITimer _sweeper;

    public RepeatSuppressingSink(ILogEventSink inner, RepeatOptions options, TimeProvider clock)
    {
        _inner = inner;
        _clock = clock;
        _window = TimeSpan.FromSeconds(Math.Max(1, options.WindowSeconds));
        _minimumLevel = options.MinimumLevel;
        _sweeper = clock.CreateTimer(_ => Sweep(force: false), null, _window, _window);
    }

    public void Emit(LogEvent logEvent)
    {
        if (logEvent.Level < _minimumLevel)
        {
            _inner.Emit(logEvent);
            return;
        }

        var kind = new Kind(
            logEvent.Properties.TryGetValue(Constants.SourceContextPropertyName, out var source) ? source.ToString() : string.Empty,
            logEvent.MessageTemplate.Text,
            logEvent.Exception?.GetType().FullName,
            logEvent.Level);
        var now = _clock.GetUtcNow();
        LogEvent? summary = null;

        lock (_gate)
        {
            if (_seen.TryGetValue(kind, out var seen) && now - seen.Since < _window)
            {
                seen.Suppressed++;
                return;
            }

            if (seen is { Suppressed: > 0 })
            {
                summary = Summary(seen, now);
            }

            if (seen is not null || _seen.Count < MaxTrackedKinds)
            {
                _seen[kind] = new Seen(now, logEvent);
            }
        }

        if (summary is not null)
        {
            _inner.Emit(summary);
        }

        _inner.Emit(logEvent);
    }

    /// <summary>Writes the count for every window that has ended (or all of them when disposing) and forgets those kinds.</summary>
    private void Sweep(bool force)
    {
        var now = _clock.GetUtcNow();
        var summaries = new List<LogEvent>();
        lock (_gate)
        {
            foreach (var (kind, seen) in _seen.ToList())
            {
                if (force || now - seen.Since >= _window)
                {
                    if (seen.Suppressed > 0)
                    {
                        summaries.Add(Summary(seen, now));
                    }

                    _seen.Remove(kind);
                }
            }
        }

        foreach (var summary in summaries)
        {
            _inner.Emit(summary);
        }
    }

    private LogEvent Summary(Seen seen, DateTimeOffset now)
    {
        var properties = new List<LogEventProperty>
        {
            new("RepeatCount", new ScalarValue(seen.Suppressed)),
            new("WindowSeconds", new ScalarValue((int)_window.TotalSeconds)),
            new("RepeatedTemplate", new ScalarValue(seen.First.MessageTemplate.Text)),
        };
        if (seen.First.Properties.TryGetValue(Constants.SourceContextPropertyName, out var source))
        {
            properties.Add(new LogEventProperty(Constants.SourceContextPropertyName, source));
        }

        return new LogEvent(now, seen.First.Level, null, SummaryTemplate, properties);
    }

    public void Dispose()
    {
        _sweeper.Dispose();
        Sweep(force: true);
        (_inner as IDisposable)?.Dispose();
    }

    private sealed record Kind(string Source, string Template, string? ExceptionType, LogEventLevel Level);

    private sealed class Seen(DateTimeOffset since, LogEvent first)
    {
        public DateTimeOffset Since { get; } = since;

        public LogEvent First { get; } = first;

        public int Suppressed { get; set; }
    }
}

public sealed class RepeatOptions
{
    public bool Enabled { get; init; } = true;

    public int WindowSeconds { get; init; } = 60;

    public LogEventLevel MinimumLevel { get; init; } = LogEventLevel.Warning;
}
