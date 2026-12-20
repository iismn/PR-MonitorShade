using System;
using System.Drawing;
using System.Linq;

namespace MonitorShade
{
    internal static class DiscoveryVerification
    {
        internal static void Run(Action<bool, string> check)
        {
            check(new uint[] {6, 11, 13, 0x80000000u}.All(DisplayKind.Embedded) &&
                !new uint[] {0, 4, 5, 10, 12, 15, 16, 0xffffffffu}.Any(DisplayKind.Embedded),
                "Only internal panel connections use the laptop illustration");
            var a = new ConnectedDisplay { DeviceName = "DISPLAY1", MonitorId = "monitor-a", Primary = true, BuiltIn = true, Bounds = new Rectangle(0, 0, 1920, 1080) };
            var b = new ConnectedDisplay { DeviceName = "DISPLAY2", MonitorId = "monitor-b", Bounds = new Rectangle(-1080, 0, 1080, 1920) };
            var ready = BrightnessDiscovery.Placeholder(a, ""); ready.Supported = true; ready.Current = 60; ready.Maximum = 100;
            var initial = BrightnessDiscovery.Merge(new[] { a }, new[] { ready }, BrightnessDiscovery.Checking);
            check(initial[0].BuiltIn && BrightnessDiscovery.Placeholder(a, "").BuiltIn &&
                !BrightnessDiscovery.Placeholder(b, "").BuiltIn, "Internal panel state survives a DDC scan");
            var added = BrightnessDiscovery.Merge(new[] { a, b }, initial, BrightnessDiscovery.Checking);
            check(added.Length == 2 && added[0].Supported && !added[1].Supported && added[1].Status == BrightnessDiscovery.Checking,
                "New display appears before DDC completes without disabling the existing display");
            var failed = BrightnessDiscovery.Merge(new[] { a, b }, initial, BrightnessDiscovery.Unavailable);
            check(failed.Length == 2 && failed[1].Id != failed[0].Id && failed[1].Status == BrightnessDiscovery.Unavailable,
                "DDC failure retains a separate monitor card and an unavailable reason");
            var late = BrightnessDiscovery.Placeholder(b, ""); late.Supported = true; late.Current = 45; late.Maximum = 100;
            var recovered = BrightnessDiscovery.Merge(new[] { a, b }, new[] { ready, late }, BrightnessDiscovery.Unavailable);
            check(recovered.All(m => m.Supported) && recovered[1].Percent == 45, "Delayed DDC response enables the newly connected monitor");
            check(BrightnessDiscovery.Merge(new[] { a }, recovered, "").Length == 1, "Unplugged displays are removed from the brightness list");
            var replacement = new ConnectedDisplay { DeviceName = "DISPLAY2", MonitorId = "different-monitor", Bounds = b.Bounds };
            check(!BrightnessDiscovery.Merge(new[] { replacement }, recovered, BrightnessDiscovery.Checking)[0].Supported,
                "Reusing DISPLAY2 for a different physical identity never inherits stale brightness support");
            var noId = new[] { new ConnectedDisplay { DeviceName = "DISPLAY3", MonitorId = "", Bounds = a.Bounds }, new ConnectedDisplay { DeviceName = "DISPLAY4", MonitorId = "", Bounds = b.Bounds } };
            var unknown = BrightnessDiscovery.Merge(noId, new DdcMonitor[0], BrightnessDiscovery.Unavailable);
            check(unknown.Select(m => m.Id).Distinct().Count() == 2 && unknown.All(m => !m.Supported), "Displays with no physical identity remain distinct and cannot receive writes");
            check(BrightnessDiscovery.Merge(new ConnectedDisplay[0], recovered, "").Length == 0, "All-disconnected topology does not retain stale cards");
            var retry = new DiscoveryRetry(); retry.Request(0, .75);
            check(!retry.Due(.5) && retry.Due(.75), "Connection bursts wait for the debounce interval");
            int old = retry.Begin(); retry.Request(1, .75); retry.Complete(old, 1.1, false);
            check(retry.Due(1.75), "An in-flight scan cannot discard a newer connection event");
            old = retry.Begin(); retry.Request(2, .75); retry.Complete(old, 100, true);
            check(retry.Due(2.75), "A stale failed result cannot postpone the replacement monitor scan");
            int token = retry.Begin(); retry.Complete(token, 3, true);
            check(!retry.Due(4.9) && retry.Due(5), "Late DDC discovery is retried after a bounded delay");
            for (int n = 0; n < 4; n++) { token = retry.Begin(); retry.Complete(token, 100 + n * 100, true); }
            check(!retry.Pending, "Unsupported monitors do not cause endless DDC polling");
            retry.Request(1000, .75); check(retry.Due(1001), "Reconnection starts a fresh retry budget after previous failures");
            token = retry.Begin(); retry.Complete(token, 1001, false);
            check(!retry.Pending, "Successful discovery stops retries");
        }
    }

    internal sealed partial class SettingsForm
    {
        internal void PreviewDiscovery(int stage) { brightnessPage.PreviewDiscovery(stage); }
    }
    internal sealed partial class BrightnessPage
    {
        private DdcMonitor[] discoveryPreviewBackup;
        internal void PreviewDiscovery(int stage)
        {
            if (!preview) throw new InvalidOperationException("Discovery verification requires preview mode.");
            if (discoveryPreviewBackup == null) discoveryPreviewBackup = monitors;
            desired.Clear(); pending.Clear();
            var first = discoveryPreviewBackup[0];
            var second = new DdcMonitor { Id = "new-monitor", Device = "DISPLAY9", Name = "External display", X = -1920,
                Width = 1920, Height = 1080, Current = 42, Maximum = 100, Supported = stage == 2, Status = stage == 2 ? "" : BrightnessDiscovery.Unavailable };
            if (stage == 3) { SetSnapshot(discoveryPreviewBackup); discoveryPreviewBackup = null; }
            else if (stage == 4) SetSnapshot(new DdcMonitor[0]);
            else if (stage == 6)
            {
                var panel = new DdcMonitor { Id = "preview-panel", Name = "Internal display", Device = "DISPLAY7",
                    BuiltIn = true, Primary = true, Width = 1920, Height = 1200, Supported = true, Current = 44, Maximum = 100 };
                SetSnapshot(new[] { panel });
            }
            else if (stage == 5)
            {
                second.Supported = true; second.Status = "";
                second.Name = "외장 디스플레이 · Studio Display UltraWide Color Reference 3840 × 2160 · " +
                    "MODELWITHANUNBROKENIDENTIFIER0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
                SetSnapshot(new[] { first, second });
            }
            else SetSnapshot(stage == 0 ? new[] { first } : new[] { first, second });
        }
    }
}
