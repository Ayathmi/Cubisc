using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    /// <summary>Pass Application.persistentDataPath in a game. Studio previews use Snapshot only.</summary>
    public sealed class StorySaveStore
    {
        internal const int MaxBytes = 16 * 1024 * 1024;
        readonly string root;
        static readonly object Commit = new object();

        public StorySaveStore(string persistentDataPath)
        {
            root = StoryFiles.ResolveInside(persistentDataPath, "saves");
            Directory.CreateDirectory(root);
        }

        static bool IsSlot(string id)
        {
            if (id == null || id.Length != 32) return false;
            foreach (char c in id)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
            return true;
        }

        string PathOf(string id)
        {
            if (!IsSlot(id)) throw new ArgumentException("存档 ID 无效");
            return StoryFiles.ResolveInside(root, id.Substring(0, 2) + "/" + id + "/save.json");
        }

        public string Save(StoryRunner runner, string slotId = null)
        {
            slotId = slotId ?? Guid.NewGuid().ToString("N");
            string file = PathOf(slotId);
            var state = JObject.Parse(runner.Snapshot());
            state["slotId"] = slotId;
            state["savedUtc"] = DateTime.UtcNow.ToString("o");
            state["kind"] = "manual";
            lock (Commit)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                StoryFiles.WriteUtf8(file, state.ToString(Formatting.Indented), MaxBytes);
            }
            return slotId;
        }

        public void Load(StoryRunner runner, string slotId)
            => runner.Restore(StoryFiles.ReadUtf8(PathOf(slotId), MaxBytes));

        public void LoadBackup(StoryRunner runner, string slotId)
        {
            PathOf(slotId);
            var file = StoryFiles.ResolveInside(root, slotId.Substring(0, 2) + "/" + slotId + "/save.json.bak");
            runner.Restore(StoryFiles.ReadUtf8(file, MaxBytes));
        }

        public IEnumerable<string> Slots()
        {
            // Directory order is deliberately unspecified. Callers may page without loading every JSON document.
            foreach (string shard in Directory.EnumerateDirectories(root))
            {
                string prefix = Path.GetFileName(shard);
                if (prefix.Length != 2 || (File.GetAttributes(shard) & FileAttributes.ReparsePoint) != 0) continue;
                foreach (string dir in Directory.EnumerateDirectories(shard))
                {
                    string id = Path.GetFileName(dir);
                    if (!IsSlot(id) || !id.StartsWith(prefix, StringComparison.Ordinal) ||
                        (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
                    if (File.Exists(PathOf(id))) yield return id;
                }
            }
        }
    }
}
