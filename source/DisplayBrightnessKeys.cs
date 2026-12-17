using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonitorShade
{
    // Consumer Control is a separate HID collection from the typing keyboard.
    // Never suppress the original report: Windows still handles it normally.
    internal sealed class DisplayBrightnessKeys : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Registration
        {
            internal ushort Page, Usage;
            internal uint Flags;
            internal IntPtr Window;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            internal uint Type, Size;
            internal IntPtr Device, Parameter;
        }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(ref Registration registration, uint count, uint size);
        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr handle, uint command, IntPtr buffer, ref uint size, uint headerSize);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")]
        private static extern uint GetDeviceInfo(IntPtr device, uint command, IntPtr buffer, ref uint size);
        [DllImport("hid.dll")]
        private static extern int HidP_GetUsages(int type, ushort page, ushort collection, [Out] ushort[] usages,
            ref uint count, IntPtr preparsedData, IntPtr report, uint reportLength);

        private const ushort Consumer = 0x0C;
        private const uint Input = 0x10000003, Preparsed = 0x20000005;
        private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(Header));
        private readonly Action<int> step;
        private readonly Timer repeat = new Timer();
        private IntPtr pressedDevice;
        private int direction, repeats;
        private bool registered;

        internal DisplayBrightnessKeys(Action<int> change)
        {
            step = change;
            repeat.Tick += delegate {
                // A missing release after a disconnect must never repeat indefinitely.
                if (++repeats > 20 || !DesktopAccess.Available()) { Reset(); return; }
                repeat.Interval = 160;
                step(direction);
            };
        }
        internal bool Register(IntPtr window)
        {
            if (registered) return true;
            var reg = new Registration { Page = Consumer, Usage = 1, Flags = 0x100 | 0x2000, Window = window }; // INPUTSINK | DEVNOTIFY
            return registered = RegisterRawInputDevices(ref reg, 1, (uint)Marshal.SizeOf(typeof(Registration)));
        }
        internal void Reset()
        {
            repeat.Stop(); direction = repeats = 0; pressedDevice = IntPtr.Zero;
        }
        public void Dispose()
        {
            Reset(); repeat.Dispose();
            if (!registered) return;
            var reg = new Registration { Page = Consumer, Usage = 1, Flags = 1 }; // RIDEV_REMOVE
            RegisterRawInputDevices(ref reg, 1, (uint)Marshal.SizeOf(typeof(Registration)));
            registered = false;
        }
        internal static int Direction(ushort[] usages, uint count)
        {
            bool up = false, down = false;
            for (int i = 0; i < count; ++i) {
                up |= usages[i] == 0x6F;
                down |= usages[i] == 0x70;
            }
            return up == down ? 0 : up ? 1 : -1;
        }
        internal void Report(IntPtr device, int next)
        {
            if (next == 0) { if (device == pressedDevice) Reset(); return; }
            if (pressedDevice == device && direction == next) return;
            Reset();
            pressedDevice = device; direction = next;
            repeat.Interval = 480; repeat.Start();
            step(next);
        }
        internal static bool ValidBatch(uint size, uint count, uint bytes)
        { return size > 0 && count > 0 && count <= 256 && (ulong)size * count <= bytes; }

        internal void HandleMessage(int message, IntPtr data)
        {
            if (!registered) return;
            if (message == 0xFE) { if (data == pressedDevice) Reset(); return; } // WM_INPUT_DEVICE_CHANGE
            if (message != 0xFF) return;
            uint length = 0, infoLength = 0;
            if (GetRawInputData(data, Input, IntPtr.Zero, ref length, HeaderSize) != 0 ||
                length < HeaderSize + 8 || length > 65536) return;
            IntPtr buffer = Marshal.AllocHGlobal((int)length), info = IntPtr.Zero;
            try {
                uint copied = GetRawInputData(data, Input, buffer, ref length, HeaderSize);
                if (copied == uint.MaxValue || copied < HeaderSize + 8 || copied != length) return;
                var h = (Header)Marshal.PtrToStructure(buffer, typeof(Header));
                if (h.Type != 2 || h.Device == IntPtr.Zero || h.Size != copied) return;
                IntPtr hid = IntPtr.Add(buffer, (int)HeaderSize);
                uint size = (uint)Marshal.ReadInt32(hid), count = (uint)Marshal.ReadInt32(hid, 4);
                if (!ValidBatch(size, count, copied - HeaderSize - 8)) return;
                if (GetDeviceInfo(h.Device, Preparsed, IntPtr.Zero, ref infoLength) != 0 ||
                    infoLength == 0 || infoLength > 1048576) return;
                info = Marshal.AllocHGlobal((int)infoLength);
                if (GetDeviceInfo(h.Device, Preparsed, info, ref infoLength) == uint.MaxValue) return;
                // Report IDs and bit offsets vary by keyboard. Decode with its own descriptor.
                var usages = new ushort[64];
                for (int i = 0; i < count; ++i) {
                    uint used = (uint)usages.Length;
                    IntPtr report = IntPtr.Add(hid, 8 + i * (int)size);
                    if (HidP_GetUsages(0, Consumer, 0, usages, ref used, info, report, size) == 0x110000 && used <= usages.Length)
                        Report(h.Device, Direction(usages, used));
                }
            }
            finally { if (info != IntPtr.Zero) Marshal.FreeHGlobal(info); Marshal.FreeHGlobal(buffer); }
        }
    }

    // Windows sends the power policy's actual percentage even on desktops with
    // no WmiMonitorBrightness provider. Its first message is a baseline, not input.
    internal sealed class WindowsBrightness : IDisposable
    {
        private static readonly Guid VideoBrightness = new Guid("aded5e82-b909-4619-9949-f5d71dac0bcb");
        [DllImport("user32.dll")]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, uint flags);
        [DllImport("user32.dll")]
        private static extern bool UnregisterPowerSettingNotification(IntPtr registration);
        private IntPtr subscription;
        private readonly Timer fallback = new Timer { Interval = 180 };
        private readonly Action<int> step, absolute;
        private int pending, level = -1;
        private bool followsWindows;
        private double lastChange = double.NegativeInfinity;
        internal WindowsBrightness(Action<int> relativeChange, Action<int> absoluteChange)
        {
            step = relativeChange; absolute = absoluteChange;
            fallback.Tick += delegate { Flush(); };
        }
        internal void Start(IntPtr window)
        {
            Guid setting = VideoBrightness;
            subscription = RegisterPowerSettingNotification(window, ref setting, 0);
        }
        internal void Notification(IntPtr data)
        {
            if (data == IntPtr.Zero || Marshal.ReadInt32(data, 16) != 4 ||
                (Guid)Marshal.PtrToStructure(data, typeof(Guid)) != VideoBrightness) return;
            SystemLevel(Marshal.ReadInt32(data, 20), IdleDimming.Now);
        }
        internal void Key(int direction) { Key(direction, subscription != IntPtr.Zero, IdleDimming.Now); }
        internal void Key(int direction, bool registered, double now)
        {
            if (!registered) { step(direction); return; }
            if (now - lastChange < 0.09) return;
            // Windows does not send a new value at the endpoints. Never keep
            // stepping past an endpoint while the key is held.
            if ((level == 0 && direction < 0) || (level == 100 && direction > 0)) {
                absolute(level);
                return;
            }
            if (followsWindows) return;
            pending = Math.Max(-100, Math.Min(100, pending + direction));
            if (!fallback.Enabled) fallback.Start();
        }
        internal void SystemLevel(int value, double now)
        {
            if (value < 0 || value > 100) return;
            if (level < 0 && pending == 0) { level = value; return; }
            if (value == level) return;
            level = value; followsWindows = true;
            Reset(); lastChange = now; absolute(value);
        }
        internal void Flush()
        {
            int delta = pending; Reset();
            if (delta != 0) step(delta);
        }
        internal void Reset() { fallback.Stop(); pending = 0; }
        public void Dispose()
        {
            Reset(); fallback.Dispose();
            if (subscription != IntPtr.Zero) UnregisterPowerSettingNotification(subscription);
            subscription = IntPtr.Zero;
        }
    }
}
