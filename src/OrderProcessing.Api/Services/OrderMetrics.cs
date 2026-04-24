using System.Diagnostics.Metrics;

namespace OrderProcessing.Api.Services;

public sealed class OrderMetrics : IDisposable
{
    private readonly Meter _meter;
    private readonly Counter<long> _counter;

    public OrderMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create("OrderProcessing");
        _counter = _meter.CreateCounter<long>(
            name: "orders.total",
            description: "Number of orders that completed processing.");
    }

    public void RecordProcessed() =>
        _counter.Add(1, new KeyValuePair<string, object?>("result", "processed"));

    public void RecordFailed() =>
        _counter.Add(1, new KeyValuePair<string, object?>("result", "failed"));

    public void Dispose() => _meter.Dispose();
}