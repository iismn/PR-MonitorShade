using System;
using System.Collections.Generic;
using System.Linq;

namespace MonitorShade
{
    // Only remember normal targets. Reading an OSD value during a refresh or
    // temporarily dimming a display must not change the next launch's target.
    internal sealed class StartupBrightness
    {
        private readonly HashSet<string> known;
        private readonly HashSet<string> handled = new HashSet<string>();
        private readonly HashSet<string> restoring = new HashSet<string>();
        private readonly Dictionary<string, int> attempts = new Dictionary<string, int>();
        internal bool Dirty { get; private set; }

        internal StartupBrightness(BrightnessPreferences settings)
        {
            known = new HashSet<string>(settings.Monitors.Select(m => m.Id));
        }

        private void Remember(BrightnessPreferences settings, MonitorBrightnessPreference item, int value, bool linked)
        {
            if (linked && settings.LinkedPercent != value) {
                settings.LinkedPercent = value;
                Dirty = true;
            }
            foreach (var p in settings.Monitors) {
                if (p.Id != item.Id && !(linked && p.Selected && known.Contains(p.Id))) continue;
                if (p.Percent != value) { p.Percent = value; Dirty = true; }
            }
        }

        internal void Manual(BrightnessPreferences settings, string id, int value)
        {
            var item = settings.Monitors.FirstOrDefault(p => p.Id == id);
            if (item == null) return;
            known.Add(id);
            handled.Add(id);
            restoring.Remove(id);
            Remember(settings, item, BrightnessSync.Clamp(value), settings.SyncEnabled && item.Selected);
        }

        internal DdcChange[] Plan(BrightnessPreferences settings, DdcMonitor[] monitors, IdleDimming idle)
        {
            var ready = monitors.Where(m => m.Supported && !string.IsNullOrEmpty(m.Id)).ToArray();
            var targets = new List<DdcChange>();
            // A pre-1.18.14 linked pair has no percentages yet. Use the same
            // brighter baseline as enabling sync, only for existing members.
            var group = settings.Monitors.Where(p => p.Selected && known.Contains(p.Id)).ToArray();
            bool migrate = settings.SyncEnabled && settings.LinkedPercent < 0 && group.Length > 1 && group.All(p => p.Percent < 0);
            if (migrate) {
                var candidates = ready.Where(m => group.Any(p => p.Id == m.Id)).Select(m => idle.Normal(m.Id, m.Percent)).ToArray();
                if (candidates.Length == group.Length) Remember(settings, group[0], candidates.Max(), true);
            }
            foreach (var m in ready) {
                if (handled.Contains(m.Id) || restoring.Contains(m.Id)) continue;
                var item = settings.Monitors.FirstOrDefault(p => p.Id == m.Id);
                if (item == null) continue;
                bool linked = settings.SyncEnabled && item.Selected && known.Contains(m.Id) && (item.Percent >= 0 || migrate);
                int target = linked && settings.LinkedPercent >= 0 ? settings.LinkedPercent : item.Percent;
                if (target < 0) {
                    // Wait for every member of a legacy linked group before choosing
                    // a baseline. The first display on a dock can be the dim one.
                    if (linked && migrate) continue;
                    // A new display starts with its own normal level. Never copy
                    // a saved value based on screen coordinates or DISPLAY number.
                    Remember(settings, item, idle.Normal(m.Id, m.Percent), false);
                    handled.Add(m.Id);
                    continue;
                }
                if (m.Percent == target && !idle.HasLevel(m.Id)) { handled.Add(m.Id); continue; }
                restoring.Add(m.Id);
                targets.Add(new DdcChange { Id = m.Id, Percent = target });
            }
            return targets.ToArray();
        }

        internal bool InProgress(string id) { return restoring.Contains(id); }
        internal void Interrupted() { restoring.Clear(); }
        internal bool Complete(string id, bool verified)
        {
            if (!restoring.Remove(id)) return false;
            int count; attempts.TryGetValue(id, out count);
            if (verified || ++count >= 3) { handled.Add(id); return false; }
            attempts[id] = count;
            return true;
        }
        internal void Save(BrightnessPreferences settings, string path)
        {
            if (!Dirty) return;
            var saved = Preferences.Read(path);
            saved.Brightness.LinkedPercent = settings.LinkedPercent;
            saved.Brightness.Monitors = settings.Monitors;
            saved.Write(path);
            Dirty = false;
        }
    }

    internal sealed partial class BrightnessPage
    {
        private StartupBrightness startupBrightness;
        internal void EnableStartupBrightness()
        { if (!preview) startupBrightness = new StartupBrightness(settings); }
        private void SaveBrightnessTargets()
        {
            if (startupBrightness == null || !startupBrightness.Dirty) return;
            try { startupBrightness.Save(settings, preferencesPath); }
            catch (Exception) { Message("다음 실행에 사용할 밝기를 저장하지 못했습니다."); }
        }
        private void RestoreStartupBrightness()
        {
            if (startupBrightness == null || idleRecoveryFault) return;
            foreach (var change in startupBrightness.Plan(settings, monitors, idle))
                Queue(change.Id, change.Percent, false, true);
            SaveBrightnessTargets();
        }
    }
}
