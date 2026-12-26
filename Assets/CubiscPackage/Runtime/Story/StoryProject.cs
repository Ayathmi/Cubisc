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
        public DialogueSkin ui = new DialogueSkin();
        public ReleaseInfo release = new ReleaseInfo();
    }

    // Images are workspace media IDs. Empty slots keep the built-in appearance.
    // Dimensions use a 1920 x 1080 design canvas and colors are plain RRGGBB.
    [Serializable]
    public sealed class DialogueSkin
    {
        public string dialogAssetId = "", optionAssetId = "", optionHoverAssetId = "";
        public string textColor = "FFFFFF", speakerColor = "6BE1DF", optionColor = "FFFFFF";
        public int fontSize = 30, optionFontSize = 26, dialogHeight = 240, optionWidth = 800;
        public int sceneFadeInMs = 350, sceneFadeOutMs = 350;
        public bool showChoiceTitle = true;

        public bool ShowsTitle(Node choice) => choice.choiceTitleMode == "Show" ||
            (choice.choiceTitleMode == "Inherit" && showChoiceTitle);
    }

    [Serializable]
    public sealed class Portrait
    {
        public string name = "", assetId = "", state = "Active";
        public int height = 88; // Percentage of the stage height.
        public int offsetY; // 1080-reference units, positive up from the normal baseline.
        // Directions are the origin on entry and the destination on exit.
        public string enter = "Fade", exit = "Fade";
        public int enterMs = 300, exitMs = 300;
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
        public string choiceTitleMode = "Inherit";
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
        // Lifetime is one run. Empty owner = global, otherwise the exact subgraph instance ID.
        public string ownerId = "";
        public int @default, min = -100, max = 100;
        public float floatDefault, floatMin = -100, floatMax = 100;
        public string stringDefault = "";
    }

    // The declaration selected by var determines which literal is used.
    [Serializable]
    public abstract class Operand
    {
        public string var = "";
        public int value;
        public float floatValue;
        public string stringValue = "";
    }

    [Serializable]
    public sealed class Test : Operand
    {
        // An empty var disables the optional Choice or variant condition.
        public string op = "gte";
    }

    [Serializable]
    public sealed class Option
    {
        public string id = "", text = "", textId = "", target = "";
        public List<Effect> effects = new List<Effect>();
        public Test condition = new Test();
    }

    [Serializable]
    public sealed class Effect : Operand
    {
        public string op = "Add";
    }

    // IDs are local to the owning Say. Both filters must match when present.
    [Serializable]
    public sealed class DialogueVariant
    {
        public string id = "", text = "", textId = "";
        public string nodeId = "", optionId = "";
        public Test condition = new Test();
    }

    [Serializable]
    public sealed class Step : Operand
    {
        // A Group step starts a folder. commandId points to the immediate parent
        // folder, or is empty at the root. Playback walks the flattened list.
        public string commandId = "", commandName = "";
        public bool background;
        public string id = "", op = "Say", speaker = "", text = "", textId = "";
        public List<DialogueVariant> variants = new List<DialogueVariant>();
        public string assetId = "", boardId = "", lane = "SFX", policy = "Queue", wait = "Accepted";
        // ShowCG and HideCG have independent presets and use durationMs for total transition time.
        public string cgTransition = "None";
        // SetScene takes an image in assetId. SetCast replaces the row from left
        // to right. An empty image ID or empty row clears just that layer.
        // A negative duration inherits the project setting. Zero cuts immediately.
        public int fadeInMs = -1, fadeOutMs = -1;
        public List<Portrait> cast = new List<Portrait>();
        public int spacing;
        public bool followSpeaker = true;
        public string focus = ""; // Optional Say override, matched by portrait name.
        // AnimatePortrait targets one visible actor by name. Flip may also set assetId.
        public string actorName = "", animation = "";
        public int durationMs;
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
