using System;
using System.IO;
using Cubisc.Story;
using Newtonsoft.Json.Linq;

namespace Cubisc.Player
{
    // The library reads only this small index on startup. All paths in the index are relative.
    public sealed class LibraryGame
    {
        internal readonly string Root;
        internal JObject Index;
        internal JObject Current => (JObject)Index["current"];
        internal JObject Previous => Index["previous"] as JObject;

        internal LibraryGame(string root, JObject index)
        {
            Root = root;
            Index = index;
        }

        public string ProjectId => (string)Index["projectId"];
        public string Title => (string)Current["title"] ?? ProjectId;
        public string ContentVersion => (string)Current["version"] ?? "";
        public long RevisionId => (long)Current["revision"];
        public string Developer => (string)Current["developer"] ?? "";
        public string Publisher => (string)Current["publisher"] ?? "";
        public string Description => (string)Current["description"] ?? "";
        public string CoverPath => ImagePath("cover");
        public string IconPath => ImagePath("icon");
        public bool CanRollback => Previous != null;
        public long PreviousRevisionId => CanRollback ? (long)Previous["revision"] : 0;
        public bool Favorite => Index.Value<bool>("favorite");
        public long PlayedSeconds => Index.Value<long>("playedSeconds");
        public DateTime LastPlayedUtc => new DateTime(Index.Value<long>("lastPlayed"), DateTimeKind.Utc);

        string ImagePath(string field)
        {
            string relative = (string)Current[field];
            if (Root == null || string.IsNullOrEmpty(relative)) return "";
            if (!relative.StartsWith("assets/", StringComparison.Ordinal)) throw new InvalidDataException("游戏封面路径无效");
            return StoryFiles.ResolveInside(DirectoryFor(Current), relative);
        }

        internal string DirectoryFor(JObject version)
        {
            string key = (string)version["directory"];
            if (!Guid.TryParseExact(key, "N", out _)) throw new InvalidDataException("修订目录无效");
            return StoryFiles.ResolveInside(Root, "revisions/" + key);
        }

        internal static JObject Describe(StoryProject project)
        {
            var release = project.release;
            string Image(string id) => string.IsNullOrEmpty(id) ? "" : project.assets.Find(m => m.id == id)?.path ?? "";
            return new JObject
            {
                ["title"] = release.DisplayTitle(project), ["version"] = project.contentVersion,
                ["revision"] = project.revisionId, ["developer"] = release.developer,
                ["publisher"] = release.publisher, ["description"] = release.description,
                ["cover"] = Image(release.coverAssetId), ["icon"] = Image(release.iconAssetId)
            };
        }
    }
}
