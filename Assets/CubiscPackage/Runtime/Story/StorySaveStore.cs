using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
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
            return Write(runner.CaptureState(true), slotId, false);
        }

        public sealed class Entry
        {
            public string Id { get; internal set; }
            public DateTime SavedUtc { get; internal set; }
            public string NodeId { get; internal set; }
            public string StepId { get; internal set; }
            public string Caption { get; internal set; }
            public bool Quick { get; internal set; }
        }

        public static string QuickId(string projectId)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("Cubisc:quick:" + projectId));
            return BitConverter.ToString(hash,0,16).Replace("-","").ToLowerInvariant();
        }

        // Per-profile progress is independent of slot rewinds. Never use a project ID
        // from an imported file as a path component.
        public string ReadHistoryPath(string projectId) =>
            StoryFiles.ResolveInside(root, QuickId(projectId) + ".read.json");

        public string SaveDialogue(DialoguePlayback session, string slotId = null)
        {
            return Write(session.SaveState(), slotId, false);
        }

        public void QuickSave(DialoguePlayback session)
            => Write(session.SaveState(), QuickId(session.ProjectId), true);

        public void LoadDialogue(DialoguePlayback session, string slotId) => session.LoadState(Read(slotId));
        public void QuickLoad(DialoguePlayback session) => LoadDialogue(session, QuickId(session.ProjectId));

        JObject Read(string id)
        {
            using var input = new StringReader(StoryFiles.ReadUtf8(PathOf(id),MaxBytes));
            using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 16 };
            var data = JObject.Load(reader,new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new InvalidDataException("Extra content");
            return data;
        }

        Entry Describe(string id, string projectId, StoryProject project)
        {
            try
            {
                var data = Read(id);
                if ((string)data["projectId"] != projectId || (string)data["slotId"] != id ||
                    !(data["cursor"] is JObject cursor)) return null;
                var entry = new Entry { Id=id, SavedUtc=(DateTime)data["savedUtc"], Quick=id==QuickId(projectId),
                    NodeId=(string)cursor["nodeId"], StepId=(string)cursor["stepId"] };
                var node = project?.nodes.Find(n => n.id == entry.NodeId);
                if (node != null)
                {
                    entry.Caption = StoryRunner.SavedText(project, data, node.title);
                    var step = node.steps?.Find(s => s.id == entry.StepId);
                    if (step?.op == "Say")
                        entry.Caption += "     " + StoryRunner.SavedSpeechText(project, data, false, step);
                }
                return entry;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException ||
                e is FormatException || e is ArgumentException || e is InvalidCastException || e is InvalidDataException ||
                e is InvalidOperationException || e is OverflowException || e is KeyNotFoundException)
            { return null; }
        }

        public IEnumerable<Entry> ForProject(string projectId, StoryProject project = null)
        {
            if (project != null && project.projectId != projectId) throw new ArgumentException(nameof(project));
            foreach (var id in Slots())
            {
                var entry = Describe(id, projectId, project);
                if (entry != null) yield return entry;
            }
        }

        string Write(JObject state, string slotId, bool quick)
        {
            slotId = slotId ?? Guid.NewGuid().ToString("N");
            string file = PathOf(slotId);
            state["slotId"] = slotId;
            state["savedUtc"] = DateTime.UtcNow.ToString("o");
            state["kind"] = quick ? "quick" : "manual";
            lock (Commit)
            {
                string projectId = (string)state["projectId"];
                if (!quick && slotId == QuickId(projectId))
                    throw new InvalidOperationException("Reserved quick slot");
                if (File.Exists(file) && (string)Read(slotId)["projectId"] != projectId)
                    throw new InvalidOperationException("Slot belongs to a different project");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                StoryFiles.WriteUtf8(file, state.ToString(Formatting.None), MaxBytes);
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

        public void Delete(string projectId, string slotId)
        {
            lock (Commit)
            {
                string file = PathOf(slotId);
                if (string.IsNullOrWhiteSpace(projectId) || (string)Read(slotId)["projectId"] != projectId)
                    throw new InvalidOperationException("Slot belongs to a different project");
                string backup = StoryFiles.ResolveInside(root, slotId.Substring(0, 2) + "/" + slotId + "/save.json.bak");
                File.Delete(backup);
                File.Delete(file);
            }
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
