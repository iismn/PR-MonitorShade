using System;
using System.IO;
using System.Linq;

namespace MonitorShade
{
    internal static class StartupBrightnessVerification
    {
        internal static void Run(Action<bool, string> check)
        {
            var a = new DdcMonitor { Id = "A", Device = "DISPLAY1", Supported = true, Current = 0, Maximum = 100 };
            var b = new DdcMonitor { Id = "B", Device = "DISPLAY5", Supported = true, Current = 50, Maximum = 100 };
            var both = new[] { a, b };
            var idle = new IdleDimming();
            var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "startup-" + Guid.NewGuid().ToString("N") + ".xml");
            try {
                File.WriteAllText(file, "<Preferences><IdleDimSeconds>43</IdleDimSeconds><Brightness><Step>7</Step><Monitors>" +
                    "<MonitorBrightnessPreference><Id>A</Id></MonitorBrightnessPreference>" +
                    "<MonitorBrightnessPreference><Id>B</Id></MonitorBrightnessPreference></Monitors></Brightness></Preferences>");
                var prefs = Preferences.Read(file).Brightness;
                check(prefs.LinkedPercent == -1 && prefs.Monitors.All(p => p.Percent == -1), "Missing startup levels are distinct from zero");
                var startup = new StartupBrightness(prefs);
                check(startup.Plan(prefs, new[] { a }, idle).Length == 0 && !startup.Dirty, "Migration waits for the second configured display");
                var changes = startup.Plan(prefs, both, idle);
                check(changes.Length == 1 && changes[0].Id == "A" && changes[0].Percent == 50, "Legacy linked 0 and 50 migrate to 50 without dimming the brighter screen");
                startup.Complete("A", true);
                check(startup.Plan(prefs, both, idle).Length == 0, "Refreshing an already restored monitor cannot force another write");
                startup.Manual(prefs, "A", 65);
                startup.Save(prefs, file);
                var loaded = Preferences.Read(file);
                check(!startup.Dirty && loaded.Brightness.LinkedPercent == 65 && loaded.Brightness.Monitors.All(p => p.Percent == 65),
                    "Linked manual input persists for every group member including disconnected displays");
                check(loaded.IdleDimSeconds == 43 && loaded.Brightness.Step == 7, "Brightness persistence preserves other preferences");
                prefs = loaded.Brightness;
                startup = new StartupBrightness(prefs);
                a.Device = "DISPLAY5"; b.Device = "DISPLAY1";
                a.Current = 91; b.Current = 2; b.Supported = false;
                changes = startup.Plan(prefs, both, idle);
                check(changes.Length == 1 && changes[0].Id == "A" && changes[0].Percent == 65, "Saved level overrides hardware after a display number change");
                startup.Complete("A", true);
                b.Supported = true;
                check(startup.Plan(prefs, both, idle).Single().Id == "B", "A late DDC endpoint restores once it becomes available");
                startup.Interrupted();
                check(startup.Plan(prefs, both, idle).Single().Id == "B", "An interrupted startup write resumes without repeating other displays");
                startup.Manual(prefs, "B", 82);
                check(!startup.Complete("B", false) && startup.Plan(prefs, both, idle).Length == 0, "Manual input cancels a stale startup retry");
                // The UI persists its sync toggle separately from slider changes.
                loaded.Brightness.SyncEnabled = false; loaded.Brightness.LinkedPercent = -1;
                loaded.Write(file);
                startup.Manual(prefs, "A", 0); startup.Manual(prefs, "B", 100); startup.Save(prefs, file);
                prefs = Preferences.Read(file).Brightness;
                startup = new StartupBrightness(prefs);
                changes = startup.Plan(prefs, new[] { b, a }, idle);
                check(!prefs.SyncEnabled && changes.Single(c => c.Id == "A").Percent == 0 && changes.Single(c => c.Id == "B").Percent == 100,
                    "Independent zero and maximum values survive a restart in reverse discovery order");
                check(startup.Complete("A", false), "First failed startup write schedules a retry");
                startup.Plan(prefs, both, idle);
                check(startup.Complete("A", false), "Second failed startup write schedules a retry");
                startup.Plan(prefs, both, idle);
                check(!startup.Complete("A", false) && !startup.Plan(prefs, both, idle).Any(), "Startup retries are bounded");
                prefs.Monitors[0].Percent = 101; prefs.Monitors[1].Percent = -5; prefs.Normalize();
                check(prefs.Monitors.All(p => p.Percent == -1), "Invalid saved percentages never become write requests");
                a.Current = 10;
                idle.Recover(new[] { new IdleRestoreRecord { Id = "A", Percent = 60 } }, 0);
                startup = new StartupBrightness(prefs);
                check(!startup.Plan(prefs, both, idle).Any() && prefs.Monitors[0].Percent == 60,
                    "The idle recovery record protects the original level during migration");
                startup.Manual(prefs, "A", 73);
                startup = new StartupBrightness(prefs);
                check(startup.Plan(prefs, both, idle).Single().Percent == 73, "A saved manual level takes precedence over stale idle dimming");
                var unknown = new DdcMonitor { Id = "C", Device = "DISPLAY1", Supported = true, Current = 39, Maximum = 100 };
                prefs.SyncEnabled = true; prefs.LinkedPercent = 70;
                startup = new StartupBrightness(prefs);
                prefs.Monitors = prefs.Monitors.Concat(new[] { new MonitorBrightnessPreference { Id = "C" } }).ToArray();
                check(!startup.Plan(prefs, new[] { unknown }, idle).Any() && prefs.Monitors.Last().Percent == 39,
                    "An unrelated new monitor cannot inherit the former display's startup target");
            }
            finally { if (File.Exists(file)) File.Delete(file); }
        }
    }
}
