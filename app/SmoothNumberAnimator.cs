using Microsoft.UI.Xaml.Media;
using System.Diagnostics;

namespace Sator;

/// Zero-idle-CPU smooth numeric interpolator driven by WinUI CompositionTarget.Rendering.
/// Automatically attaches when any number changes and detaches the instant all animations settle.
public sealed class SmoothNumberAnimator
{
    private sealed class TweenEntry
    {
        public double StartValue;
        public double CurrentValue;
        public double TargetValue;
        public long StartTicks;
        public double DurationSec;
        public Action<double> Apply = static _ => { };
        public bool Active;
    }

    private readonly Dictionary<string, TweenEntry> _entries = new(StringComparer.Ordinal);
    private readonly List<string> _removeScratch = new();
    private bool _subscribed;

    public void AnimateTo(string key, double target, Action<double> apply, double durationMs = 380.0, double epsilon = 0.05)
    {
        if (!double.IsFinite(target)) target = 0;

        if (!_entries.TryGetValue(key, out var entry))
        {
            entry = new TweenEntry
            {
                StartValue = target,
                CurrentValue = target,
                TargetValue = target,
                Apply = apply,
                Active = false
            };
            _entries[key] = entry;
            apply(target);
            return;
        }

        entry.Apply = apply;

        if (Math.Abs(entry.TargetValue - target) <= epsilon)
        {
            if (!entry.Active)
                apply(target);
            return;
        }

        entry.StartValue = entry.CurrentValue;
        entry.TargetValue = target;
        entry.StartTicks = Stopwatch.GetTimestamp();
        entry.DurationSec = Math.Max(0.08, durationMs / 1000.0);
        entry.Active = true;

        EnsureSubscribed();
    }

    public void RemovePrefix(string prefix)
    {
        if (_entries.Count == 0) return;
        _removeScratch.Clear();
        foreach (var k in _entries.Keys)
        {
            if (k.StartsWith(prefix, StringComparison.Ordinal))
                _removeScratch.Add(k);
        }
        for (int i = 0; i < _removeScratch.Count; i++)
            _entries.Remove(_removeScratch[i]);
        _removeScratch.Clear();
    }

    public void Clear()
    {
        _entries.Clear();
        Detach();
    }

    private void EnsureSubscribed()
    {
        if (_subscribed) return;
        _subscribed = true;
        CompositionTarget.Rendering += OnRendering;
    }

    private void Detach()
    {
        if (!_subscribed) return;
        _subscribed = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, object e)
    {
        long now = Stopwatch.GetTimestamp();
        double invFreq = 1.0 / Stopwatch.Frequency;
        bool anyActive = false;

        foreach (var entry in _entries.Values)
        {
            if (!entry.Active) continue;

            double elapsed = (now - entry.StartTicks) * invFreq;
            double t = Math.Clamp(elapsed / entry.DurationSec, 0.0, 1.0);
            // Smooth cubic-out easing: fast responsive start, silky settle
            double eased = 1.0 - Math.Pow(1.0 - t, 3.0);
            entry.CurrentValue = entry.StartValue + (entry.TargetValue - entry.StartValue) * eased;

            if (t >= 1.0)
            {
                entry.CurrentValue = entry.TargetValue;
                entry.Active = false;
            }
            else
            {
                anyActive = true;
            }

            entry.Apply(entry.CurrentValue);
        }

        if (!anyActive)
            Detach();
    }
}
