using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MonitorShade
{
    internal sealed partial class BrightnessPage
    {
        private readonly IdleDimming idle = new IdleDimming();
        private readonly IdleBlackout blackout = new IdleBlackout(bounds => new ManualCover(bounds));
        internal Action<string, bool> IdleCoverHold { set { blackout.Hold = value; } }
        private readonly IdleRecovery idleRecovery = new IdleRecovery(IdleRecovery.DefaultDirectory);
        private readonly Timer idleTimer = new Timer { Interval = 150 };
        private MonitorInput monitorInput;
        private bool idleEnabled, idleUnavailable, idleClosing, idleRecoveryFault;
        private int idleDelay = 60, idlePercent = 10;
        private double idleScanAfter;
        private string[] idleDevices = new string[0];
        internal void ConfigureIdle(bool enabled, int delay, int percent, string[] devices)
        {
            if (disposed || idleClosing) return;
            if (enabled != idleEnabled || delay != idleDelay || percent != idlePercent) {
                blackout.Clear();
                idle.ResetActivity(IdleDimming.Now);
                idle.RestoreAll();
            }
            foreach (string device in idleDevices.Except(devices)) blackout.Release(device);
            foreach (var monitor in monitors.Where(m => devices.Contains(m.Device) && !idleDevices.Contains(m.Device))) idle.Input(monitor.Id, monitor.Percent, IdleDimming.Now);
            idleEnabled = enabled; idleDelay = delay; idlePercent = percent; idleDevices = devices;
            if (preview) return;
            if (enabled || idle.HasLevels) idleTimer.Start();
        }
        private void InitializeIdle() { idleTimer.Tick += async delegate { await IdleTick(); }; ReconcileIdleRecovery(); }
        private void ReconcileIdleRecovery()
        {
            if (preview || disposed) return;
            try {
                idle.Recover(idleRecovery.ReadAll().Where(r => !pending.ContainsKey(r.Id)).ToArray(), IdleDimming.Now);
                idleRecoveryFault = false;
                if (idle.HasLevels && !idleClosing) idleTimer.Start();
            }
            catch { idleRecoveryFault = true; Message("밝기 복원 기록을 읽지 못해 자동 밝기 감소를 중지했습니다."); }
        }
        private Dictionary<string, int> NormalDesired()
        {
            return monitors.Where(m => m.Supported).GroupBy(m => m.Id).ToDictionary(g => g.Key, g => desired.ContainsKey(g.Key) ? desired[g.Key] : idle.Normal(g.Key, g.First().Percent));
        }
        private async Task IdleTick()
        {
            if (disposed || preview || idleClosing) return;
            bool available = !suspended && DesktopAccess.Available();
            if (!available || !idleEnabled || (idleRecoveryFault && idlePercent != 0))
            {
                blackout.Clear();
                if (monitorInput != null) { monitorInput.Dispose(); monitorInput = null; }
                if (!available) { idleUnavailable = true; return; }
            }
            if (idleUnavailable) { idleUnavailable = false; idle.ResetActivity(IdleDimming.Now); idle.RestoreAll(); }
            if (idleEnabled && (!idleRecoveryFault || idlePercent == 0) && monitorInput == null)
            {
                try { monitorInput = new MonitorInput(); }
                catch { idleEnabled = false; idle.RestoreAll(); Message("입력 감시를 시작하지 못해 자동 밝기 감소를 중지했습니다."); }
            }
            if (monitorInput != null)
            {
                var inputs = monitorInput.Drain();
                foreach (var monitor in monitors) { double when; if (inputs.TryGetValue(MonitorInput.Handle(monitor), out when)) idle.Input(monitor.Id, monitor.Percent, when); }
                if (idlePercent == 0) {
                    try { blackout.Update(monitors, idleDevices, idle, idleDelay, IdleDimming.Now); }
                    catch {
                        blackout.Clear(); idle.ResetActivity(IdleDimming.Now);
                        Message("검은 화면을 표시하지 못했습니다.");
                    }
                }
            }
            if (busy || pending.Count > 0) return;
            if (lastRead == DateTime.MinValue && (idleEnabled || idle.HasLevels)) {
                if (IdleDimming.Now >= idleScanAfter) { idleScanAfter = IdleDimming.Now + 5; await Refresh(false); }
                return;
            }
            // A missing second monitor must not block restoration of the first.
            if (idle.NeedsDiscovery(monitors) && IdleDimming.Now >= idleScanAfter) {
                idleScanAfter = IdleDimming.Now + 5; await Refresh(false); return;
            }
            var batch = idle.Plan(monitors, idleDevices, idleEnabled && !idleRecoveryFault, idleDelay, IdleDimming.Now, idlePercent);
            if (batch.Length > 0) await ApplyIdle(batch);
            if (!idleEnabled && !idle.HasLevels) idleTimer.Stop();
        }
        private async Task ApplyIdle(IdleDimming.Command[] batch)
        {
            busy = true;
            int generation = deviceGeneration;
            try {
                var result = await client.Send(new DdcRequest { Action = "set", Changes = batch.Select(c => new DdcChange { Id = c.Level.Id, Percent = c.Percent, IdleDim = c.Dimming, IdleRestore = !c.Dimming }).ToArray() });
                if (disposed || generation != deviceGeneration) return;
                foreach (var command in batch) {
                    var item = result.Monitors.FirstOrDefault(m => m.Id == command.Level.Id);
                    idle.Complete(command, item != null && item.Verified, IdleDimming.Now, item != null && item.Supported ? (int?)item.Percent : null, item == null ? -1 : item.BeforeChangePercent);
                    Card card;
                    if (!cards.TryGetValue(command.Level.Id, out card)) continue;
                    if (item != null && item.Supported) { card.Monitor.Current = item.Current; card.Monitor.Maximum = item.Maximum; }
                    if (!pending.ContainsKey(command.Level.Id)) UpdateCard(card, card.Monitor.Percent, item != null && item.Verified ? "" : "자동 밝기 변경 확인 실패 · DDC/CI 상태를 확인하세요.");
                }
                lastRead = DateTime.UtcNow;
            }
            finally { ReconcileIdleRecovery(); busy = false; if (!disposed && pending.Count > 0) debounce.Start(); }
        }
        internal async Task RestoreIdleBeforeExit()
        {
            idleClosing = true; idleTimer.Stop(); blackout.Clear();
            if (monitorInput != null) { monitorInput.Dispose(); monitorInput = null; }
            if (preview || suspended || !DesktopAccess.Available()) return;
            // Let an in-flight DDC write finish before sending the final restore.
            while (busy && !disposed) await Task.Delay(50);
            if (disposed) return;
            if (pending.Count > 0) await Flush();
            ReconcileIdleRecovery();
            if (!idle.HasLevels) return;
            idle.RestoreAll();
            var batch = idle.Plan(monitors, new string[0], false, idleDelay, IdleDimming.Now);
            if (batch.Length > 0) await ApplyIdle(batch);
        }
        private void DisposeIdle() { blackout.Clear(); idleTimer.Dispose(); if (monitorInput != null) { monitorInput.Dispose(); monitorInput = null; } }
        internal void VerifyIdleBehavior(Action<bool, string> check)
        {
            if (!preview) throw new InvalidOperationException("Preview only");
            var a = monitors[0]; var b = monitors[1];
            var memory = new StartupBrightness(settings);
            memory.Manual(settings, a.Id, 58);
            check(GroupPreferences().All(p => p.Percent == 58), "Editing the brightness group preserves the saved normal levels");
            check(ApplySettings() && settings.LinkedPercent == 58 && settings.Monitors.All(p => p.Percent == 58), "Saving hotkeys preserves the startup levels");
            settings.LinkedPercent = -1;
            foreach (var p in settings.Monitors) p.Percent = -1;
            uint originalA = a.Current, originalB = b.Current;
            desired.Clear(); pending.Clear(); a.Current = b.Current = 60;
            QueueDelta(0, 73);
            check(pending.Count == 2 && pending.Values.All(p => p == 73), "Windows level sets both selected monitors to the same exact brightness");
            QueueDelta(0, 90); QueueDelta(0, 80); QueueDelta(0, 0);
            check(pending.Count == 2 && pending.Values.All(p => p == 0), "Rapid Windows changes coalesce to the latest absolute level including zero");
            QueueDelta(0, 100);
            check(pending.Count == 2 && pending.Values.All(p => p == 100), "A reversal reaches the exact Windows maximum on both screens");
            windowsBatch = false;
            desired.Clear(); pending.Clear();
            double now = IdleDimming.Now;
            idle.Manual(a.Id, now); idle.Manual(b.Id, now);
            var dim = idle.Plan(monitors, new[] { a.Device }, true, 60, now + 61).Single();
            a.Current = 10; idle.Complete(dim, true, now + 61);
            QueueStep(a.Id, 5);
            check(pending.Count == 2 && pending.Values.All(p => p == 65) && !idle.HasLevels, "Manual linked increase restores an idle 10/60 pair directly to 65/65");
            QueueStep(b.Id, -5);
            check(pending.Values.All(p => p == 60), "A subsequent linked decrease uses the queued common target");
            desired.Clear(); pending.Clear();
            a.Current = 10; b.Current = 60;
            Find<System.Windows.Controls.CheckBox>("BrightnessSync").IsChecked = false;
            Find<System.Windows.Controls.CheckBox>("BrightnessSync").IsChecked = true;
            check(pending.Count == 2 && pending.Values.All(p => p == 60), "Enabling brightness sync immediately aligns 10/60 to 60/60");
            desired.Clear(); pending.Clear(); a.Current = 60; b.Current = 60;
            idle.Manual(a.Id, now); dim = idle.Plan(monitors, new[] { a.Device }, true, 60, now + 61).Single();
            a.Current = 10; idle.Complete(dim, true, now + 61); idle.Input(a.Id, 10, now + 62);
            QueueMaster(42);
            check(!idle.HasLevels && pending.Values.All(p => p == 42), "Direct brightness input cancels an active automatic restore for every linked monitor");
            check(idle.Plan(monitors, new[] { a.Device }, true, 60, IdleDimming.Now).Length == 0, "Cancelled automatic restoration cannot overwrite the latest manual value");
            desired.Clear(); pending.Clear(); debounce.Stop(); a.Current = originalA; b.Current = originalB; SetSnapshot(monitors);
        }
    }
}
