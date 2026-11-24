using System.Diagnostics.Metrics;
using System.Diagnostics;
using System.Collections.Concurrent;
using LoopGame.Application.Dtos.AiNarrative.Requests;

namespace LoopGame.Application.Services.LearningAndContentServices;

public sealed class NarrativeGenerationMetrics : IDisposable
{
    private const int SampleCapacity = 2048;
    private readonly Meter _meter = new("LoopGame.NarrativeGeneration", "1.0.0");
    private readonly Counter<long> _operations;
    private readonly Counter<long> _repairs;
    private readonly Counter<long> _fallbacks;
    private readonly Counter<long> _failures;
    private readonly Histogram<double> _latencyMs;
    private readonly Queue<double> _latencySamples = new();
    private readonly object _sampleLock = new();
    private readonly ConcurrentDictionary<string, long> _counts = new(StringComparer.Ordinal);

    public NarrativeGenerationMetrics()
    {
        _operations = _meter.CreateCounter<long>("narrative.generation.operations");
        _repairs = _meter.CreateCounter<long>("narrative.generation.repairs");
        _fallbacks = _meter.CreateCounter<long>("narrative.generation.fallbacks");
        _failures = _meter.CreateCounter<long>("narrative.generation.failures");
        _latencyMs = _meter.CreateHistogram<double>("narrative.generation.duration", "ms");
    }

    public void RecordOperation(NarrativeTrigger trigger, string outcome, double elapsedMs)
    {
        var tags = new TagList { { "trigger", trigger.ToString() }, { "outcome", outcome } };
        _operations.Add(1, tags);
        _counts.AddOrUpdate($"operation.{outcome}", 1, (_, count) => count + 1);
        _latencyMs.Record(elapsedMs, new TagList { { "trigger", trigger.ToString() } });
        lock (_sampleLock)
        {
            _latencySamples.Enqueue(elapsedMs);
            while (_latencySamples.Count > SampleCapacity)
                _latencySamples.Dequeue();
        }
    }

    public void RecordRepair(NarrativeTrigger trigger, bool succeeded)
    {
        _repairs.Add(1, new TagList { { "trigger", trigger.ToString() }, { "succeeded", succeeded } });
        _counts.AddOrUpdate(succeeded ? "repair.succeeded" : "repair.failed", 1, (_, count) => count + 1);
    }

    public void RecordFallback(NarrativeTrigger trigger, string reason)
    {
        _fallbacks.Add(1, new TagList { { "trigger", trigger.ToString() }, { "reason", reason } });
        _counts.AddOrUpdate("fallback.used", 1, (_, count) => count + 1);
    }

    public void RecordFailure(NarrativeTrigger trigger, string reason)
    {
        _failures.Add(1, new TagList { { "trigger", trigger.ToString() }, { "reason", reason } });
        _counts.AddOrUpdate($"failure.{reason}", 1, (_, count) => count + 1);
    }

    public IReadOnlyDictionary<string, long> GetCounts() => new Dictionary<string, long>(_counts);

    public (double P50Milliseconds, double P95Milliseconds) GetLatencyPercentiles()
    {
        double[] samples;
        lock (_sampleLock)
            samples = _latencySamples.Order().ToArray();

        if (samples.Length == 0)
            return (0, 0);

        return (Percentile(samples, 0.50), Percentile(samples, 0.95));
    }

    private static double Percentile(double[] sorted, double percentile)
    {
        var index = (int)Math.Ceiling(percentile * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }

    public void Dispose() => _meter.Dispose();
}
