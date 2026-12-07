using BudgetTracker.Api.Http;
using Microsoft.Extensions.Time.Testing;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using Xunit;

namespace BudgetTracker.IntegrationTests.Platform;

public sealed class RepeatSuppressingSinkTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));
    private readonly Collected _written = new();
    private readonly RepeatSuppressingSink _sink;

    public RepeatSuppressingSinkTests() =>
        _sink = new RepeatSuppressingSink(_written, new RepeatOptions { WindowSeconds = 60, MinimumLevel = LogEventLevel.Warning }, _clock);

    public void Dispose() => _sink.Dispose();

    private LogEvent Event(string template, LogEventLevel level = LogEventLevel.Error, Exception? exception = null, string source = "Tests") =>
        new(_clock.GetUtcNow(), level, exception, new MessageTemplateParser().Parse(template),
            [new LogEventProperty("SourceContext", new ScalarValue(source))]);

    private static object? Value(LogEvent e, string name) => ((ScalarValue)e.Properties[name]).Value;

    [Fact]
    public void Identical_errors_inside_the_window_are_written_once_then_counted()
    {
        for (var i = 0; i < 5; i++)
        {
            _sink.Emit(Event("Database unreachable", exception: new TimeoutException()));
        }

        Assert.Single(_written.Events);

        _clock.Advance(TimeSpan.FromSeconds(61));

        Assert.Equal(2, _written.Events.Count);
        var summary = _written.Events[1];
        Assert.Equal(4, Value(summary, "RepeatCount"));
        Assert.Equal("Database unreachable", Value(summary, "RepeatedTemplate"));
        Assert.Equal("Tests", Value(summary, "SourceContext"));
        Assert.Equal(LogEventLevel.Error, summary.Level);
    }

    [Fact]
    public void After_the_window_the_same_error_is_written_again()
    {
        _sink.Emit(Event("Database unreachable"));
        _sink.Emit(Event("Database unreachable"));
        _clock.Advance(TimeSpan.FromSeconds(61));
        _sink.Emit(Event("Database unreachable"));

        Assert.Equal(["Database unreachable", "Previous message repeated {RepeatCount} more times in {WindowSeconds} s: {RepeatedTemplate}", "Database unreachable"],
            _written.Events.Select(e => e.MessageTemplate.Text));
    }

    [Fact]
    public void A_single_occurrence_gets_no_summary()
    {
        _sink.Emit(Event("Once"));
        _clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Single(_written.Events);
    }

    [Fact]
    public void Different_messages_sources_exceptions_and_levels_are_kept_apart()
    {
        _sink.Emit(Event("Database unreachable"));
        _sink.Emit(Event("Email failed"));
        _sink.Emit(Event("Database unreachable", source: "Other"));
        _sink.Emit(Event("Database unreachable", exception: new TimeoutException()));
        _sink.Emit(Event("Database unreachable", LogEventLevel.Warning));

        Assert.Equal(5, _written.Events.Count);
    }

    [Fact]
    public void Information_and_below_always_pass_through()
    {
        for (var i = 0; i < 3; i++)
        {
            _sink.Emit(Event("HTTP {RequestMethod} {RequestPath} responded {StatusCode}", LogEventLevel.Information));
        }

        Assert.Equal(3, _written.Events.Count);
    }

    [Fact]
    public void Shutting_down_writes_the_pending_count()
    {
        _sink.Emit(Event("Database unreachable"));
        _sink.Emit(Event("Database unreachable"));
        _sink.Emit(Event("Database unreachable"));

        _sink.Dispose();

        Assert.Equal(2, Value(_written.Events[^1], "RepeatCount"));
    }

    private sealed class Collected : ILogEventSink
    {
        private readonly List<LogEvent> _events = [];

        public IReadOnlyList<LogEvent> Events
        {
            get
            {
                lock (_events)
                {
                    return [.. _events];
                }
            }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (_events)
            {
                _events.Add(logEvent);
            }
        }
    }
}
