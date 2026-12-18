using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MonitorShade
{
    // Look up the active connector for each GDI source. Display numbers,
    // primary status, monitor names and DDC availability cannot identify a laptop.
    internal static class DisplayKind
    {
        private const uint ActivePaths = 2;
        private const int InsufficientBuffer = 122;
        [StructLayout(LayoutKind.Sequential)]
        private struct Adapter { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Source { public Adapter Adapter; public uint Id, Mode, Flags; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Target
        {
            public Adapter Adapter;
            public uint Id, Mode, Technology, Rotation, Scaling;
            public uint Numerator, Denominator, ScanLine, Available, Flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Path { public Source From; public Target To; public uint Flags; }
        // QueryDisplayConfig requires a buffer even though only paths are read.
        [StructLayout(LayoutKind.Sequential, Size=64)]
        private struct Mode { public uint Type; }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        private struct SourceName
        {
            public uint Type, Size;
            public Adapter Adapter;
            public uint Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Device;
        }
        [DllImport("user32.dll", ExactSpelling=true)]
        private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll", ExactSpelling=true)]
        private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] Path[] data,
            ref uint modes, [Out] Mode[] modeData, IntPtr topology);
        [DllImport("user32.dll", ExactSpelling=true)]
        private static extern int DisplayConfigGetDeviceInfo(ref SourceName name);

        internal static bool Embedded(uint connector)
        {
            // LVDS, embedded DisplayPort / UDI and the generic internal panel.
            return connector == 6 || connector == 11 || connector == 13 || connector == 0x80000000u;
        }
        internal static HashSet<string> InternalPanels()
        {
            var panels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int attempt=0; attempt<3; ++attempt)
            {
                uint pc, mc;
                if (GetDisplayConfigBufferSizes(ActivePaths, out pc, out mc) != 0 || pc == 0) break;
                var paths = new Path[pc];
                int error = QueryDisplayConfig(ActivePaths, ref pc, paths, ref mc, new Mode[mc], IntPtr.Zero);
                if (error == InsufficientBuffer) continue; // topology changed during enumeration
                if (error != 0) break;
                for (int i=0; i<pc; i++)
                {
                    if (!Embedded(paths[i].To.Technology)) continue;
                    var name = new SourceName { Type=1, Size=(uint)Marshal.SizeOf(typeof(SourceName)),
                        Adapter=paths[i].From.Adapter, Id=paths[i].From.Id };
                    if (DisplayConfigGetDeviceInfo(ref name)==0 && !String.IsNullOrEmpty(name.Device))
                        panels.Add(name.Device);
                }
                break;
            }
            return panels;
        }
    }
}
