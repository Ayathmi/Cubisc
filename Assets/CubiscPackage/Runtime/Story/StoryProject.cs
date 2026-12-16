using System;
using System.Collections.Generic;

namespace Cubisc.Story
{
    // Shared fields for Unity serialization and the story handoff.
    [Serializable]
    public sealed class StoryProject
    {
        // A disk save advances this number. contentVersion is only the editable release label.
        public long revisionId;
        public string projectId = "", title = "", entry = "", contentVersion = "1.0.0";
        public List<Node> nodes = new List<Node>();
        public List<SubgraphAsset> subgraphs = new List<SubgraphAsset>();
        public List<Variable> variables = new List<Variable>();
        public List<Media> assets = new List<Media>();
        public List<Board> boards = new List<Board>();
    }

    [Serializable]
    public sealed class Node
    {
        public string id = "", type = "Block", title = "", parent = "";
        // Instance-local node and step IDs are deliberately independent of the asset.
        // Only linked group roots need the mapping for Apply and Revert.
        public string prefabId = "";
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string, string> prefabBindings;
        public bool exposeFallback;
        public float x, y;
        public string next = "", fallback = "", then = "", @else = "";
        public string text = "", textId = "";
        public Test test = new Test();
        public List<Step> steps = new List<Step>();
        public List<Option> options = new List<Option>();
    }

    [Serializable]
    public sealed class Variable
    {
        // Old projects used a readable id. Keep every reference on that original id.
        public string name = "";
        [Newtonsoft.Json.JsonIgnore]
        public string DisplayName => string.IsNullOrWhiteSpace(name) ? id : name;
        public string id = "", type = "int", scope = "run";
        public int @default, min = -100, max = 100;
    }

    [Serializable]
    public sealed class Test
    {
        // An empty var is the optional Choice condition's "always visible" value.
        public string var = "", op = "gte";
        public int value;
    }

    [Serializable]
    public sealed class Option
    {
        public string id = "", text = "", textId = "", target = "";
        public List<Effect> effects = new List<Effect>();
        public Test condition = new Test();
    }

    [Serializable]
    public sealed class Effect
    {
        public string op = "Add", var = "";
        public int value;
    }

    [Serializable]
    public sealed class Step
    {
        // A Group step starts a folder. commandId points to the immediate parent
        // folder, or is empty at the root. Playback walks the flattened list.
        public string commandId = "", commandName = "";
        public bool background;
        public string id = "", op = "Say", speaker = "", text = "", textId = "";
        public string assetId = "", boardId = "", lane = "SFX", policy = "Queue", wait = "Accepted";
        public string var = "";
        public int value, durationMs;
    }

    [Serializable]
    public sealed class Media
    {
        public string id = "", kind = "", path = "", sha256 = "";
        public int frameCount;
        public float sourceFps;
    }

    [Serializable]
    public sealed class Board
    {
        public string id = "", name = "";
        [Newtonsoft.Json.JsonIgnore]
        public string DisplayName => string.IsNullOrWhiteSpace(name) ? id : name;
        public int durationMs = 1800;
        public int fps = 60, visualTracks = 2, audioTracks = 1;
        public List<Clip> clips = new List<Clip>();
    }

    [Serializable]
    public sealed class Clip
    {
        public string id = "", op = "ShowCG", assetId = "", track = "cg";
        public string lane = "SFX", policy = "Queue", wait = "Accepted";
        public int startMs, durationMs;
        public int layer, sourceFrame, fadeInFrames, fadeOutFrames;
        public string transitionIn = "None", transitionOut = "None";
        public int animated;
        public FilmKey pose = FilmKey.Default;
        public List<FilmKey> keys = new List<FilmKey>();
        public float from, to = 1;
        public bool hold;

        public Clip CopyForEdit()
        {
            var draft=(Clip)MemberwiseClone();
            draft.keys=new List<FilmKey>(keys);
            return draft;
        }
    }
}
