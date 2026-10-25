using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Serialization;

namespace MonitorShade
{
    public sealed class IdleRestoreRecord
    {
        public string Id = "";
        public int Percent;
    }

    // A write-ahead record, separate from portable UI settings. It survives an
    // app update, worker timeout, Windows shutdown, or interrupted hardware write.
    internal sealed class IdleRecovery
    {
        private readonly string directory;
        internal static string DefaultDirectory { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonitorShade", "IdleRecovery"); } }
        internal IdleRecovery(string directory) { this.directory = directory; }
        private string PathFor(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Missing physical monitor identity.");
            using (var hash = SHA256.Create()) return Path.Combine(directory, BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(id))).Replace("-", "") + ".xml");
        }
        private IdleRestoreRecord ReadFile(string path)
        {
            IdleRestoreRecord record;
            using (var stream = File.OpenRead(path)) record = (IdleRestoreRecord)new XmlSerializer(typeof(IdleRestoreRecord)).Deserialize(stream);
            if (record == null || string.IsNullOrWhiteSpace(record.Id) || record.Percent < 0 || record.Percent > 100 || !string.Equals(path, PathFor(record.Id), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid idle brightness recovery record.");
            return record;
        }
        internal IdleRestoreRecord Read(string id) { string path = PathFor(id); return File.Exists(path) ? ReadFile(path) : null; }
        internal IdleRestoreRecord[] ReadAll()
        {
            var records = new System.Collections.Generic.List<IdleRestoreRecord>();
            if (!Directory.Exists(directory)) return records.ToArray();
            foreach (string path in Directory.GetFiles(directory, "*.xml")) {
                try { records.Add(ReadFile(path)); }
                catch (FileNotFoundException) { } // A finishing worker already restored it.
            }
            return records.ToArray();
        }
        private void Save(string id, int percent)
        {
            if (percent < 0 || percent > 100) throw new ArgumentOutOfRangeException("percent");
            string path = PathFor(id), temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(directory);
            try {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) {
                    new XmlSerializer(typeof(IdleRestoreRecord)).Serialize(stream, new IdleRestoreRecord { Id = id, Percent = percent });
                    stream.Flush(true);
                }
                if (!Native.MoveFileEx(temporary, path, 0x1 | 0x8)) throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        // Must run before SetVCPFeature. If persistence fails, the caller must
        // not dim the hardware. Repeated dim attempts keep the first original.
        internal uint Prepare(DdcChange change, uint current, uint maximum, out int original)
        {
            original = DdcMath.Percent(current, maximum);
            if (!change.IdleDim && !change.IdleRestore) {
                // Explicit user input is also a safe way to replace a corrupt
                // record: save the known requested value, never guess its old value.
                if (File.Exists(PathFor(change.Id))) Save(change.Id, change.Percent);
                return DdcMath.Raw(change.Percent, maximum);
            }
            var record = Read(change.Id);
            if (change.IdleDim) {
                uint target = DdcMath.Target(change, current, maximum);
                if (record == null && target < current) { Save(change.Id, original); record = Read(change.Id); }
                if (record != null) original = record.Percent;
                return target;
            }
            if (change.IdleRestore) {
                // A manual write may already have resolved this record. Never
                // apply a stale in-memory restore over that user's newer value.
                return record == null ? current : DdcMath.Raw(record.Percent, maximum);
            }
            throw new InvalidOperationException("Unknown recovery operation.");
        }
        internal void Confirm(DdcChange change)
        {
            if (change.IdleDim) return;
            string path = PathFor(change.Id);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
