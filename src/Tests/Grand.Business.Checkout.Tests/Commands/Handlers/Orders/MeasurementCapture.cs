using System.Diagnostics.Metrics;
using Grand.Infrastructure.Diagnostics;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

//listeners are process-wide: a test tells its own measurements apart by their tags
internal sealed class MeasurementCapture : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly List<(string Instrument, double Value, Dictionary<string, object?> Tags)> _measurements = [];

    public MeasurementCapture()
    {
        _listener.InstrumentPublished = (instrument, listener) => {
            if (instrument.Meter.Name == GrandDiagnostics.Name)
                listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
        _listener.Start();
    }

    public List<(double Value, Dictionary<string, object?> Tags)> Of(string instrument, string tag, string value)
    {
        lock (_measurements)
        {
            return _measurements
                .Where(m => m.Instrument == instrument && Equals(m.Tags.GetValueOrDefault(tag), value))
                .Select(m => (m.Value, m.Tags))
                .ToList();
        }
    }

    private void Add(string instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var copy = tags.ToArray().ToDictionary(x => x.Key, x => x.Value);
        lock (_measurements)
        {
            _measurements.Add((instrument, value, copy));
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
    }
}
