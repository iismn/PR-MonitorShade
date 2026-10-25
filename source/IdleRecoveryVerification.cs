using System;
using System.IO;
using System.Linq;

namespace MonitorShade
{
    internal static class IdleRecoveryVerification
    {
        internal static void Run(Action<bool, string> check)
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "recovery-test-" + Guid.NewGuid().ToString("N"));
            try {
                var store = new IdleRecovery(folder); int original;
                var dim = new DdcChange { Id = "physical-left", Percent = 10, IdleDim = true };
                check(store.ReadAll().Length == 0, "A clean installation does not guess a restore value for existing 10-percent brightness");
                uint target = store.Prepare(dim, 60, 100, out original);
                check(target == 10 && original == 60 && new IdleRecovery(folder).Read(dim.Id).Percent == 60, "Original brightness is durably readable before the first dim hardware write");
                store.Confirm(dim);
                check(store.Read(dim.Id).Percent == 60, "Successful dimming retains recovery data until brightness is restored");
                store.Prepare(dim, 10, 100, out original);
                check(original == 60 && store.Read(dim.Id).Percent == 60, "A timed-out dim retry cannot save temporary 10 percent as the original");
                var otherDim = new DdcChange { Id = "physical-right", Percent = 10, IdleDim = true };
                store.Prepare(otherDim, 85, 100, out original);
                check(store.ReadAll().Length == 2, "Each physical monitor has an independent recovery record");

                // Simulate loss of every controller and worker memory value at reboot.
                store = new IdleRecovery(folder);
                var afterBoot = new IdleDimming(); afterBoot.Recover(store.ReadAll(), 0);
                var left = new DdcMonitor { Id = dim.Id, Device = "renumbered-display", Supported = true, Current = 10, Maximum = 100 };
                var stranger = new DdcMonitor { Id = "new-monitor", Device = "old-display-number", Supported = true, Current = 10, Maximum = 100 };
                var commands = afterBoot.Plan(new[] { left, stranger }, new string[0], false, 60, 0);
                check(commands.Length == 1 && commands[0].Level.Id == dim.Id && commands[0].Percent == 60 && commands[0].Final,
                    "Restart restores the exact physical monitor even when monitoring is off and display numbers change");
                check(afterBoot.NeedsDiscovery(new[] { left }), "Disconnected recovery monitors keep discovery retries active");
                var restore = new DdcChange { Id = dim.Id, Percent = 10, IdleRestore = true };
                check(store.Prepare(restore, 10, 100, out original) == 60, "Recovery uses the persisted original, not a stale dimmed UI target");
                check(new IdleRecovery(folder).Read(dim.Id).Percent == 60, "Interrupted or failed restoration keeps the record for another startup");
                store.Confirm(restore); afterBoot.Complete(commands[0], true, 1);
                check(store.Read(dim.Id) == null && store.Read(otherDim.Id).Percent == 85, "Verified restore removes only the restored monitor record");
                check(store.Prepare(restore, 72, 100, out original) == 72, "Stale restoration after a completed manual change cannot overwrite current brightness");
                var right = new DdcMonitor { Id = otherDim.Id, Device = "right", Supported = true, Current = 10, Maximum = 100 };
                check(afterBoot.Plan(new[] { right }, new string[0], false, 60, 2).Single().Percent == 85, "A monitor connected after login receives its own saved original brightness");

                var manual = new DdcChange { Id = otherDim.Id, Percent = 65 };
                check(store.Prepare(manual, 10, 100, out original) == 65 && new IdleRecovery(folder).Read(otherDim.Id).Percent == 65,
                    "Manual brightness replaces recovery intent before writing hardware");
                var restartAfterManual = new IdleDimming(); restartAfterManual.Recover(new IdleRecovery(folder).ReadAll(), 0);
                check(restartAfterManual.Plan(new[] { right }, new string[0], false, 60, 0).Single().Percent == 65, "Restart after an interrupted manual write uses 65, not the old 85");
                store.Confirm(manual); check(store.ReadAll().Length == 0, "Verified manual adjustment cancels durable automatic restoration");

                store.Prepare(dim, 60, 100, out original); // power loss before any hardware write
                var beforeDimCrash = new IdleDimming(); beforeDimCrash.Recover(new IdleRecovery(folder).ReadAll(), 0); left.Current = 60;
                var alreadyNormal = beforeDimCrash.Plan(new[] { left }, new string[0], false, 60, 0).Single();
                check(alreadyNormal.Final && store.Prepare(restore, 60, 100, out original) == 60, "Power loss before dimming produces a hardware-confirmed no-op restore");
                store.Confirm(restore); beforeDimCrash.Complete(alreadyNormal, true, 1);
                check(!beforeDimCrash.HasLevels && store.ReadAll().Length == 0, "No-op recovery clears both memory and disk after confirmation");

                check(store.Prepare(dim, 5, 100, out original) == 5 && store.ReadAll().Length == 0, "A monitor below 10 percent creates no guessed recovery value and is never raised");
                check(store.Prepare(dim, 140, 200, out original) == 20 && original == 70, "Recovery stores percentages for monitors whose VCP maximum is not 100");
                check(store.Prepare(restore, 20, 200, out original) == 140, "Original brightness maps back to the monitor's raw VCP range");
                store.Confirm(restore);

                // A failed durable write must throw before a caller may send DDC.
                string blocked = Path.Combine(folder, "not-a-directory"); File.WriteAllText(blocked, "fixture");
                bool rejected = false;
                try { new IdleRecovery(blocked).Prepare(dim, 60, 100, out original); } catch (IOException) { rejected = true; }
                check(rejected, "An unwritable recovery location prevents automatic dimming before a hardware command");
                store.Prepare(dim, 60, 100, out original);
                string recordPath = Directory.GetFiles(folder, "*.xml").Single(); File.WriteAllText(recordPath, "invalid XML");
                rejected = false; try { store.Prepare(dim, 60, 100, out original); } catch (InvalidOperationException) { rejected = true; }
                check(rejected && File.ReadAllText(recordPath) == "invalid XML", "Corrupt records are preserved and block dimming instead of guessing a replacement");
                var explicitValue = new DdcChange { Id = dim.Id, Percent = 42 };
                check(store.Prepare(explicitValue, 10, 100, out original) == 42 && store.Read(dim.Id).Percent == 42, "An explicit manual value safely replaces a corrupt recovery record");
                store.Confirm(explicitValue);
            }
            finally {
                // Only files in this uniquely generated test directory are removed.
                if (Directory.Exists(folder)) { foreach (var file in Directory.GetFiles(folder)) File.Delete(file); Directory.Delete(folder); }
            }
        }
    }
}
