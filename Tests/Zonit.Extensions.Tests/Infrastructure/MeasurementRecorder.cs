using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Zonit.Extensions.Website.Authentication;

namespace Zonit.Extensions.Tests.Infrastructure;

/// <summary>
/// Records the <c>Zonit.Extensions.Website</c> meter of one <see cref="IMeterFactory"/> — one test's
/// services — so tests running in parallel never see each other's measurements.
/// </summary>
internal sealed class MeasurementRecorder : IDisposable
{
    private readonly MeterListener _listener = new();

    public MeasurementRecorder(IMeterFactory scope, bool keep = true)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == SessionAuthenticationMetrics.MeterName && ReferenceEquals(instrument.Meter.Scope, scope))
            {
                Instruments.Enqueue(instrument);
                listener.EnableMeasurementEvents(instrument);
            }
        };

        if (keep)
            _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
                Measurements.Enqueue(new Measured(instrument.Name, value, tags.ToArray())));
        else
            _listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref _total, value));

        _listener.Start();
    }

    private long _total;

    public ConcurrentQueue<Instrument> Instruments { get; } = new();

    public ConcurrentQueue<Measured> Measurements { get; } = new();

    /// <summary>Everything measured, when not keeping the measurements.</summary>
    public long Total => Interlocked.Read(ref _total);

    /// <summary>The sum of <paramref name="instrument"/> where <paramref name="tag"/> is <paramref name="value"/>.</summary>
    public long Sum(string instrument, string tag, string value)
        => Measurements
            .Where(m => m.Instrument == instrument && m.Tags.Any(t => t.Key == tag && Equals(t.Value, value)))
            .Sum(m => m.Value);

    public long Sum(string instrument) => Measurements.Where(m => m.Instrument == instrument).Sum(m => m.Value);

    public void Dispose() => _listener.Dispose();
}

internal sealed record Measured(string Instrument, long Value, KeyValuePair<string, object?>[] Tags);
