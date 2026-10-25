using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace MonitorShade
{
    // Temporary dimming never replaces the user's normal brightness.
    internal sealed class IdleDimming
    {
        internal sealed class Level
        {
            internal string Id;
            internal int Normal;
            internal bool Restoring, OriginalCaptured;
            internal double RetryAfter;
        }
        internal sealed class Command
        {
            internal Level Level;
            internal int Percent;
            internal bool Final, Dimming;
        }
        private readonly Dictionary<string, double> activity = new Dictionary<string, double>();
        private readonly Dictionary<string, Level> levels = new Dictionary<string, Level>();
        internal bool HasLevels { get { return levels.Count != 0; } }
        internal bool NeedsDiscovery(DdcMonitor[] monitors) { return levels.Keys.Any(id => !monitors.Any(m => m.Id == id && m.Supported)); }
        internal int Normal(string id, int current) { Level level; return levels.TryGetValue(id, out level) ? level.Normal : current; }
        internal void Input(string id, int current, double now)
        {
            double previous; activity[id] = activity.TryGetValue(id, out previous) ? Math.Max(previous, now) : now;
            Level level;
            if (levels.TryGetValue(id, out level) && !level.Restoring)
            { level.Restoring = true; level.RetryAfter = 0; }
        }
        internal void Manual(string id, double now) { levels.Remove(id); activity[id] = now; }
        internal void RestoreAll() { foreach (var level in levels.Values) { level.Restoring = true; level.RetryAfter = 0; } }
        internal void Recover(IdleRestoreRecord[] records, double now)
        {
            foreach (var record in records) {
                Level level;
                if (levels.TryGetValue(record.Id, out level)) { level.Normal = record.Percent; level.OriginalCaptured = true; }
                else {
                    levels[record.Id] = new Level { Id = record.Id, Normal = record.Percent, Restoring = true, OriginalCaptured = true };
                    activity[record.Id] = now;
                }
            }
        }
        internal void ResetActivity(double now) { foreach (var id in activity.Keys.ToArray()) activity[id] = now; }
        internal Command[] Plan(DdcMonitor[] monitors, string[] devices, bool enabled, int delay, double now)
        {
            var result = new List<Command>();
            foreach (var monitor in monitors.Where(m => m.Supported))
            {
                double last;
                if (!activity.TryGetValue(monitor.Id, out last)) activity[monitor.Id] = last = now;
                bool eligible = enabled && devices.Contains(monitor.Device, StringComparer.OrdinalIgnoreCase);
                Level level;
                if (!levels.TryGetValue(monitor.Id, out level))
                {
                    if (!eligible || now - last < delay || monitor.Percent <= 10) continue;
                    level = new Level { Id = monitor.Id, Normal = monitor.Percent };
                    levels.Add(monitor.Id, level);
                }
                if (!eligible) level.Restoring = true;
                if (now < level.RetryAfter) continue;
                int target = level.Restoring ? level.Normal : 10;
                bool final = level.Restoring;
                // Final restores still go through the worker when cached values
                // match, so fresh hardware readback can resolve the durable record.
                if (target == monitor.Percent && !final) continue;
                result.Add(new Command { Level = level, Percent = target, Final = final, Dimming = !level.Restoring });
            }
            return result.ToArray();
        }
        internal void Complete(Command command, bool verified, double now, int? actual = null, int before = -1)
        {
            Level current;
            // A user change may have cancelled this command while DDC was in flight.
            if (!levels.TryGetValue(command.Level.Id, out current) || !ReferenceEquals(current, command.Level)) return;
            // The worker reads the physical value immediately before its first dim write.
            // A monitor's OSD or another app may have changed it since our last scan.
            if (command.Dimming && !current.OriginalCaptured && before >= 0) {
                current.OriginalCaptured = true;
                if (before <= 10) { levels.Remove(current.Id); activity[current.Id] = now; return; }
                current.Normal = before;
            }
            if (!verified) { current.RetryAfter = current.Restoring && command.Dimming ? now : now + 30; return; }
            if (command.Final) { levels.Remove(current.Id); activity[current.Id] = now; }
        }
        internal static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }
    }

    // Record only a monitor handle and activity time; no keys or text are retained.
    internal sealed class MonitorInput : IDisposable
    {
        private readonly object sync = new object();
        private readonly Dictionary<IntPtr, double> events = new Dictionary<IntPtr, double>();
        private readonly ManualResetEvent ready = new ManualResetEvent(false);
        private readonly Thread thread;
        private readonly LayoutNative.HookProc mouseCallback, keyCallback;
        private IntPtr mouse, keyboard;
        private uint threadId;
        private Exception error;
        internal MonitorInput()
        {
            mouseCallback = Mouse; keyCallback = Key;
            thread = new Thread(Run) { IsBackground = true, Name = "MonitorShade monitor activity" };
            thread.Start(); ready.WaitOne();
            if (error != null) { thread.Join(); ready.Dispose(); throw error; }
        }
        private void Run()
        {
            try {
                threadId = LayoutNative.GetCurrentThreadId(); LayoutNative.MSG message;
                LayoutNative.PeekMessage(out message, IntPtr.Zero, 0, 0, 0);
                mouse = LayoutNative.SetWindowsHookEx(14, mouseCallback, LayoutNative.GetModuleHandle(null), 0);
                keyboard = LayoutNative.SetWindowsHookEx(13, keyCallback, LayoutNative.GetModuleHandle(null), 0);
                if (mouse == IntPtr.Zero || keyboard == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                ready.Set();
                while (LayoutNative.GetMessage(out message, IntPtr.Zero, 0, 0) > 0) { LayoutNative.TranslateMessage(ref message); LayoutNative.DispatchMessage(ref message); }
            }
            catch (Exception e) { error = e; ready.Set(); }
            finally { if (mouse != IntPtr.Zero) LayoutNative.UnhookWindowsHookEx(mouse); if (keyboard != IntPtr.Zero) LayoutNative.UnhookWindowsHookEx(keyboard); }
        }
        private void Record(IntPtr monitor) { if (monitor != IntPtr.Zero) lock (sync) events[monitor] = IdleDimming.Now; }
        private IntPtr Mouse(int code, IntPtr kind, IntPtr data)
        {
            if (code >= 0) Record(MonitorFromPoint(new Native.Point { X = Marshal.ReadInt32(data), Y = Marshal.ReadInt32(data, 4) }, 0));
            return LayoutNative.CallNextHookEx(mouse, code, kind, data);
        }
        private IntPtr Key(int code, IntPtr kind, IntPtr data)
        {
            if (code >= 0) Record(MonitorFromWindow(LayoutNative.GetForegroundWindow(), 2));
            return LayoutNative.CallNextHookEx(keyboard, code, kind, data);
        }
        internal Dictionary<IntPtr, double> Drain() { lock (sync) { var copy = new Dictionary<IntPtr, double>(events); events.Clear(); return copy; } }
        internal static IntPtr Handle(DdcMonitor m) { return MonitorFromPoint(new Native.Point { X = m.X + m.Width / 2, Y = m.Y + m.Height / 2 }, 0); }
        public void Dispose() { LayoutNative.PostThreadMessage(threadId, 0x12, IntPtr.Zero, IntPtr.Zero); thread.Join(2000); ready.Dispose(); }
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Native.Point point, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    }
}
