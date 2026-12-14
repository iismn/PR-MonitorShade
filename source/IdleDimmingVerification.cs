using System;
using System.IO;
using System.Linq;

namespace MonitorShade
{
    internal static class IdleDimmingVerification
    {
        private sealed class TestCover : IManualCover
        {
            internal bool Visible;
            public void Cover() { Visible = true; }
            public void Dispose() { Visible = false; }
        }

        private static void CheckBlackout(Action<bool, string> check)
        {
            var a = new DdcMonitor { Id = "A", Device = "left", X = -900, Width = 900, Height = 1600 };
            var b = new DdcMonitor { Id = "B", Device = "right", Width = 1600, Height = 900, Supported = true, Current = 65, Maximum = 100 };
            var monitors = new[] { a, b }; var devices = new[] { "left", "right" };
            var clock = new IdleDimming();
            var windows = new System.Collections.Generic.List<TestCover>();
            using (var group = new WatchGroup()) {
                var black = new IdleBlackout(area => {
                    var window = new TestCover(); windows.Add(window); return window;
                }) { Hold = group.HoldIdle };
                black.Update(monitors, devices, clock, 5, 0);
                clock.Input("B", 65, 4);
                black.Update(monitors, devices, clock, 5, 4.9);
                check(windows.Count == 0, "Blackout waits for the entire delay");
                black.Update(monitors, devices, clock, 5, 5);
                check(windows.Count == 1 && windows[0].Visible && group.Held("left") && !group.Held("right"), "Only the idle non-DDC monitor is black");
                black.Update(monitors, devices, clock, 5, 10);
                check(windows.Count == 2 && group.Held("right"), "Second screen blacks independently without replacing the first overlay");
                check(clock.Plan(monitors, devices, true, 5, 10, 0).Length == 0 && !clock.HasLevels, "Zero creates no DDC write or brightness recovery state");
                clock.Input("A", 0, 11);
                black.Update(monitors, devices, clock, 5, 11);
                check(!windows[0].Visible && windows[1].Visible && !group.Held("left"), "Input wakes only the relevant display");
                group.Hold("right", true);
                black.Update(new[] { a }, devices, clock, 5, 12);
                check(!windows[1].Visible && group.Held("right"), "Unplugging releases idle shade without cancelling a manual hold");
                group.Hold("right", false);
                black.Update(monitors, new[] { "left" }, clock, 5, 16);
                black.Clear();
                check(windows.Count == 3 && windows.All(w => !w.Visible) && !group.Held("left") && !group.Held("right"), "Selection and cleanup release all idle windows and holds");
            }
        }

        internal static void Run(Action<bool, string> check)
        {
            CheckBlackout(check);
            var a = new DdcMonitor { Id = "A", Device = "left", Current = 60, Maximum = 100, Supported = true };
            var b = new DdcMonitor { Id = "B", Device = "right", Current = 65, Maximum = 100, Supported = true };
            var monitors = new[] { a, b }; var devices = new[] { "left", "right" }; var idle = new IdleDimming();
            check(idle.Plan(monitors, devices, true, 60, 0).Length == 0, "Idle dimming starts with a full grace period");
            idle.Input("B", 65, 59);
            var dim = idle.Plan(monitors, devices, true, 60, 61);
            check(dim.Length == 1 && dim[0].Level.Id == "A" && dim[0].Percent == 10, "Input on the right monitor does not keep the left monitor bright");
            a.Current = 10; idle.Complete(dim[0], true, 61);
            check(idle.Normal("A", 10) == 60, "Dimming keeps the original 60 percent independently of the temporary 10 percent");
            check(idle.Plan(monitors, devices, true, 60, 62).Length == 0, "An already dimmed monitor generates no repeated DDC writes");
            idle.Input("A", 10, 63);
            var fade = idle.Plan(monitors, devices, true, 60, 63.01).Single();
            check(fade.Percent == 60 && fade.Final, "Activity requests the original brightness in one DDC write without intermediate fade steps");
            idle.Input("A", a.Percent, 64);
            var final = idle.Plan(monitors, devices, true, 60, 64.7).Single();
            check(final.Percent == 60 && final.Final, "Repeated activity keeps the same one-step restoration target");
            a.Current = 60; idle.Complete(final, true, 64.7);
            check(!idle.HasLevels, "Confirmed restoration releases the temporary brightness state");
            idle.Input("B", 65, 124);
            dim = idle.Plan(monitors, devices, true, 60, 125); a.Current = 10;
            idle.Manual("A", 125); a.Current = 70;
            idle.Complete(dim[0], true, 125.1);
            check(idle.Normal("A", 70) == 70 && !idle.HasLevels, "An in-flight dim response cannot resurrect a cancelled restore after manual adjustment");
            check(idle.Plan(monitors, devices, true, 60, 126).Length == 0, "Manual adjustment resets the per-monitor idle timer");
            idle.Input("B", 65, 186); dim = idle.Plan(monitors, devices, true, 60, 187); a.Current = 10;
            idle.Complete(dim.Single(), false, 187);
            check(idle.Plan(monitors, devices, true, 60, 188).Length == 0, "Failed DDC writes back off instead of retrying continuously");
            idle.Input("A", 10, 189); final = idle.Plan(monitors, devices, true, 60, 191).Single();
            check(final.Percent == 70, "Activity retries restoration after a failed dim write");
            idle.RestoreAll();
            check(idle.Plan(monitors, devices, false, 60, 192).Single().Percent == 70, "Disabling dimming restores the original brightness immediately");
            check(idle.Plan(new[] { b }, devices, false, 60, 193).Length == 0 && idle.HasLevels, "A disconnected monitor retains restoration intent without writing to a different monitor");
            a.Current = 10;
            check(idle.Plan(monitors, devices, false, 60, 194).Single().Percent == 70, "The same monitor is restored after reconnection");
            var low = new DdcMonitor { Id = "low", Device = "left", Supported = true, Current = 5, Maximum = 100 };
            var lowIdle = new IdleDimming(); lowIdle.Plan(new[] { low }, devices, true, 1, 0);
            check(lowIdle.Plan(new[] { low }, devices, true, 1, 2).Length == 0, "Dimming never raises a monitor that is already below 10 percent");
            var ignored = new IdleDimming(); ignored.Plan(monitors, new[] { "right" }, true, 1, 0);
            check(ignored.Plan(monitors, new[] { "right" }, true, 1, 2).All(c => c.Level.Id == "B"), "Only selected protection monitors can be dimmed");
            var racing = new IdleDimming(); a.Current = 60;
            racing.Plan(new[] { a }, devices, true, 1, 0);
            var inFlight = racing.Plan(new[] { a }, devices, true, 1, 2).Single();
            racing.Input(a.Id, 60, 2.1); a.Current = 10;
            racing.Complete(inFlight, true, 2.2, 10);
            var resumed = racing.Plan(new[] { a }, devices, true, 1, 3).Single();
            check(resumed.Percent == 60 && resumed.Final, "Input during an in-flight dim write requests the original brightness immediately afterward");
            var failed = new IdleDimming(); a.Current = 60;
            failed.Plan(new[] { a }, devices, true, 1, 0); inFlight = failed.Plan(new[] { a }, devices, true, 1, 2).Single();
            failed.Input(a.Id, 60, 2.1); failed.Complete(inFlight, false, 2.2, 60); failed.RestoreAll();
            var noDimRestore = failed.Plan(new[] { a }, devices, false, 1, 3).Single();
            check(noDimRestore.Percent == 60 && noDimRestore.Final, "A failed dim write does not lower brightness during recovery");
            failed.Complete(noDimRestore, true, 3);
            check(!failed.HasLevels, "Hardware-confirmed no-op restoration clears temporary state");
            var external = new IdleDimming(); a.Current = 65;
            external.Plan(new[] { a }, devices, true, 1, 0); inFlight = external.Plan(new[] { a }, devices, true, 1, 2).Single();
            external.Complete(inFlight, true, 2.2, 10, 42);
            check(external.Normal(a.Id, 10) == 42, "Restoration uses the actual pre-dim hardware level after an external OSD change");
            external.Complete(inFlight, true, 33, 10, 10);
            check(external.Normal(a.Id, 10) == 42, "Retry readback of our own dimmed value cannot replace the original brightness");
            check(DdcMath.Target(new DdcChange { Percent = 10, IdleDim = true }, 5, 100) == 5, "The DDC worker never raises an externally lowered 5 percent monitor to 10");
            check(DdcMath.Target(new DdcChange { Percent = 65 }, 10, 100) == 65, "Manual brightness writes bypass the idle dimming clamp");
            var custom = new IdleDimming();
            custom.Plan(new[] { a }, devices, true, 5, 0, 27);
            var customDim = custom.Plan(new[] { a }, devices, true, 5, 6, 27).Single();
            check(customDim.Percent == 27 && customDim.Dimming, "Custom idle percentage reaches the worker");
            custom.Complete(customDim, true, 6, 27, 64); a.Current = 27;
            var restore = custom.Plan(new[] { a }, devices, true, 5, 7, 0).Single();
            check(restore.Final && restore.Percent == 64, "Switching from dim to blackout restores the original brightness");
            custom.Complete(restore, true, 7); a.Current = 64;
            check(!custom.Plan(new[] { a }, devices, true, 5, 15, 100).Any(), "100 percent never brightens a monitor");
            customDim = custom.Plan(new[] { a }, devices, true, 5, 16, 30).Single();
            custom.Complete(customDim, true, 16, 20, 20);
            check(!custom.HasLevels, "An external level below the configured target stays untouched");
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MonitorShade-idle-" + Guid.NewGuid().ToString("N") + ".xml");
            try {
                File.WriteAllText(path, "<Preferences><WaitValue>60</WaitValue><Minutes>false</Minutes></Preferences>");
                var p = Preferences.Read(path); check(!p.IdleDimEnabled && p.IdleDimSeconds == 60, "Existing settings keep dimming opt-in with a 60-second default");
                check(p.IdleDimPercent == 10, "Old preferences retain the 10 percent target");
                p.IdleDimPercent = 0; p.Write(path);
                check(Preferences.Read(path).IdleDimPercent == 0, "Black screen preference survives restart");
                p.IdleDimPercent = 101; p.Write(path);
                check(Preferences.Read(path).IdleDimPercent == 10, "Invalid saved percentage falls back to 10");
                p.IdleDimPercent = 37;
                p.IdleDimEnabled = true; p.IdleDimSeconds = 23; p.Write(path);
                p = Preferences.Read(path); check(p.IdleDimEnabled && p.IdleDimSeconds == 23, "Idle dimming preference and delay persist");
                check(p.IdleDimPercent == 37, "Custom idle brightness persists");
                p.IdleDimSeconds = 0; p.Write(path); check(Preferences.Read(path).IdleDimSeconds == 60, "Invalid saved dim delay falls back to a valid default");
            } finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
