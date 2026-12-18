using System;
using System.Collections.Generic;
using System.Linq;

namespace MonitorShade
{
    // Display enumeration is independent of DDC. Even a monitor with no physical
    // handle must have its own card, and must never become a brightness write target.
    internal static class BrightnessDiscovery
    {
        internal const string Checking = "DDC/CI 밝기 지원 확인 중…";
        internal const string Unavailable = "DDC/CI 밝기 조절을 사용할 수 없습니다. 미지원이거나 모니터 설정에서 꺼져 있을 수 있습니다.";
        internal static string Id(string identity, string device, int index)
        { return string.IsNullOrEmpty(identity) ? "display:" + device + "|" + index : identity + "|" + index; }
        internal static DdcMonitor Placeholder(ConnectedDisplay display, string status)
        {
            return new DdcMonitor { Id = Id(display.MonitorId, display.DeviceName, 0), Device = display.DeviceName,
                Name = DdcWorker.MonitorName(display.MonitorId, display.DeviceName), Primary = display.Primary, BuiltIn = display.BuiltIn,
                X = display.Bounds.X, Y = display.Bounds.Y, Width = display.Bounds.Width, Height = display.Bounds.Height,
                Status = status };
        }
        internal static DdcMonitor[] Merge(ConnectedDisplay[] connected, IEnumerable<DdcMonitor> readings, string missingStatus)
        {
            var result = new List<DdcMonitor>();
            foreach (var display in connected)
            {
                var found = readings.Where(m => m.Device == display.DeviceName &&
                    m.Id == Id(display.MonitorId, display.DeviceName, m.PhysicalIndex)).ToArray();
                if (found.Length == 0) result.Add(Placeholder(display, missingStatus));
                else foreach (var item in found) {
                    item.X = display.Bounds.X; item.Y = display.Bounds.Y;
                    item.Width = display.Bounds.Width; item.Height = display.Bounds.Height; item.Primary = display.Primary; item.BuiltIn = display.BuiltIn;
                    result.Add(item);
                }
            }
            return result.OrderByDescending(m => m.Primary).ThenBy(m => m.X).ThenBy(m => m.Y).ToArray();
        }
    }

    // Connection events can arrive while a scan or write is in flight. Keep the
    // newest request and retry late DDC endpoints without polling them indefinitely.
    internal sealed class DiscoveryRetry
    {
        private static readonly double[] Delays = { 2, 5, 15, 30 };
        private int revision, attempt;
        private double due;
        internal bool Pending { get; private set; }
        internal void Request(double now, double delay)
        { revision++; attempt = 0; Pending = true; due = now + delay; }
        internal bool Due(double now) { return Pending && now >= due; }
        internal int Begin() { Pending = false; return revision; }
        internal void Complete(int token, double now, bool retry)
        {
            if (token != revision || !retry || attempt >= Delays.Length) return;
            due = now + Delays[attempt++]; Pending = true;
        }
    }
}
