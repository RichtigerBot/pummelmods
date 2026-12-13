using System;
using System.Collections.Generic;
using System.Linq;

namespace AvatarSkins
{
    /// <summary>Frame times of a measuring window: average FPS, 1 % low, slowest frame. Unity-free for tests.</summary>
    public sealed class FrameStats
    {
        private readonly List<float> _ms = new List<float>();

        public int Count => _ms.Count;
        public void Add(float seconds) { if (seconds > 0) _ms.Add(seconds * 1000f); }
        public void Clear() => _ms.Clear();

        public double AvgFps => _ms.Count == 0 ? 0 : 1000.0 * _ms.Count / _ms.Sum();
        public double AvgMs => _ms.Count == 0 ? 0 : _ms.Average();
        public double MaxMs => _ms.Count == 0 ? 0 : _ms.Max();

        /// <summary>FPS of the slowest 1 % of frames (at least one frame).</summary>
        public double Low1Fps
        {
            get
            {
                if (_ms.Count == 0) return 0;
                int n = Math.Max(1, _ms.Count / 100);
                double avg = _ms.OrderByDescending(x => x).Take(n).Average();
                return avg > 0 ? 1000.0 / avg : 0;
            }
        }

        public string Summary() => $"{AvgFps:0} fps (1% low {Low1Fps:0}, {AvgMs:0.0} ms, max {MaxMs:0.0} ms, {Count} frames)";
    }
}

namespace AvatarSkins
{
    public static class PerfRules
    {
        /// <summary>
        /// Which part limits the frame rate: "gpu" if the GPU needs most of the frame, "cpu" if the CPU does,
        /// "vsync/cap" if both are clearly faster than the frame (waiting for the monitor or the frame limit), else "mixed".
        /// </summary>
        public static string Bottleneck(double frameMs, double cpuMs, double gpuMs, bool capped)
        {
            if (frameMs <= 0) return "";
            if (cpuMs <= 0 && gpuMs <= 0) return "unknown";
            if (gpuMs >= 0.85 * frameMs && gpuMs >= cpuMs) return "gpu";
            if (cpuMs >= 0.85 * frameMs) return "cpu";
            if (capped && Math.Max(cpuMs, gpuMs) < 0.75 * frameMs) return "vsync/cap";
            return "mixed";
        }
    }
}
