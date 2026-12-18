#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Linq;
using Cubisc.Story;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Node = Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        async UniTask CheckTypedAuthoring(Func<string, UniTask> capture)
        {
            var previous = P;
            var before = baseline;
            var savedUndo = undo.ToArray();
            var savedRedo = redo.ToArray();
            var previousSection = section;
            var previousSelection = current;
            var previousGroup = group;
            var pending = dirty;
            var oldPan = pan;
            var oldZoom = zoom;
            var oldLanguage = English;
            void Require(bool ok, string what)
            {
                if (!ok) throw new InvalidOperationException("Typed dialogue authoring: " + what);
            }
            T Find<T>(Transform parent, string key, int index = 0) where T : Component
            {
                var component = parent.GetComponentsInChildren<T>().Where(x => x.name == key).Skip(index).FirstOrDefault();
                Require(component, "missing " + key);
                return component;
            }
            void Tap(Transform parent, string key, int index = 0) => Find<Button>(parent, key, index).onClick.Invoke();
            void Type(Transform parent, string key, string value)
            {
                var f = Find<InputField>(parent, key);
                f.SetTextWithoutNotify(value);
                f.onEndEdit.Invoke(value);
            }
            Variable CreateVariable(string key, string type, string literal, bool local = false)
            {
                Tap(sidebar, "新建变量");
                if (local) Tap(popup, "Variable.Scope.Local");
                Tap(popup, "Variable.Type." + type);
                Type(popup, "Variable.Name", key);
                Tap(popup, "确定");
                var v = P.variables.Single(item => item.name == key && item.ownerId == (local ? group : ""));
                var tile = Find<RectTransform>(sidebar, "Variable." + v.id);
                Require(tile.GetComponentsInChildren<Image>().Any(i => i.name == TypeIcon(type)), "sidebar type icon");
                Type(tile, "Variable.Default", literal);
                return v;
            }
            async UniTask CheckTypePicker(bool english)
            {
                English = english;
                EditorPage();
                Fit();
                Tap(sidebar, T("新建变量"));
                Require(!popup.GetComponentsInChildren<Button>().Any(b => b.name == "Variable.Scope.Local"),
                    "local creation on the root");
                var tabs = Find<RectTransform>(popup, "Types");
                var keys = new[] { "int", "float", "string" };
                var buttons = keys.Select(k => Find<Button>(tabs, "Variable.Type." + k)).ToArray();
                var labels = buttons.Select(b => b.GetComponentInChildren<Text>()).ToArray();
                void Verify(int selected)
                {
                    Require(tabs.childCount == keys.Length, "type buttons replaced");
                    for (int i = 0; i < keys.Length; i++)
                    {
                        var button = buttons[i];
                        var rect = (RectTransform)button.transform;
                        var label = labels[i];
                        Require(button.isActiveAndEnabled && label.isActiveAndEnabled &&
                            rect.anchoredPosition == new Vector2(i * 164, 0) && rect.sizeDelta == new Vector2(156, 38),
                            "type row position");
                        Require(label.text == TypeLabel(keys[i]) && label.alignment == TextAnchor.MiddleCenter &&
                            label.rectTransform.anchoredPosition + label.rectTransform.rect.center == rect.rect.center &&
                            label.preferredWidth <= label.rectTransform.rect.width, "type caption moved or clipped");
                        Require(button.GetComponentsInChildren<Image>().Any(img => img.name == "check") == (selected == i),
                            "type selection marker");
                    }
                }
                Verify(0);
                foreach (int index in new[] { 2, 0, 1, 1, 2, english ? 2 : 1 })
                {
                    buttons[index].onClick.Invoke();
                    Verify(index);
                }
                await capture(english ? "VariableTypesEnglish" : "VariableTypes");
                Verify(english ? 2 : 1);
                Tap(popup, T("取消"));
            }
            async UniTask CheckLocalVariables()
            {
                Project = NewStory("港口 · 局部变量");
                var first = N("scene");
                first.title = "等候渡船";
                first.steps[0].text = "离码头还有 ";
                var pier = new Node { id = "pier", title = "码头", type = "Subgraph", x = 382, y = 76 };
                var shore = new Node { id = "shore", title = "彼岸", type = "Subgraph", x = 704, y = 76 };
                var second = new Node { id = "arrived", title = "抵达", parent = shore.id, next = "end",
                    steps = { new Step { id = "at-shore", text = "还需步行 {距离}" } } };
                P.nodes.AddRange(new[] { pier, shore, second });
                first.parent = pier.id;
                first.next = second.id;
                baseline = EditSnapshot(P);
                group = "";
                SelectOnly("");
                EditorPage();
                var score = CreateVariable("好感度", "int", "15");
                EnterGroup(shore.id);
                var there = CreateVariable("距离", "float", "4.25", true);
                EnterGroup(pier.id);
                var hero = CreateVariable("旅客", "string", "小雨");
                Tap(sidebar, "新建变量");
                Tap(popup, "Variable.Scope.Local");
                Tap(popup, "Variable.Type.float");
                Type(popup, "Variable.Name", "距离");
                await capture("LocalVariable");
                Tap(popup, "确定");
                var here = P.variables.Single(v => v.ownerId == pier.id);
                Type(Find<RectTransform>(sidebar, "Variable." + here.id), "Variable.Default", "1.5");
                Require(!sidebar.GetComponentsInChildren<RectTransform>().Any(t => t.name == "Variable." + there.id),
                    "other subgraph variables hidden");
                SelectOnly(first.id);
                RefreshGraph();
                Tap(detail, "Insert.Placeholder", 1);
                var grid = Find<RectTransform>(popup, "Variable picker");
                Require(grid.GetComponentsInChildren<Button>().Length == 3 &&
                    !grid.GetComponentsInChildren<Button>().Any(b => b.name == "Pick.Variable." + there.id), "scope in picker");
                foreach (var item in new[] { score, hero, here })
                {
                    var card = Find<Button>(grid, "Pick.Variable." + item.id);
                    Require(card.GetComponentsInChildren<Image>().Any(i => i.name == TypeIcon(item.type)) &&
                        card.GetComponentsInChildren<Text>().Any(t => t.text == TypeLabel(item.type)), "gallery icon and type");
                }
                await capture("VariablePicker");
                Find<InputField>(popup, "Variable.Search").text = "距离";
                Require(grid.GetComponentsInChildren<Button>().Length == 1, "gallery search");
                Tap(popup, "Pick.Variable." + here.id);
                Require(first.steps[0].text.EndsWith("{距离}") && ReferencesFor("var", here.id).Count == 1 &&
                    ReferencesFor("var", there.id).Count == 1, "scope in references");
                Tap(Find<RectTransform>(sidebar, "Variable." + here.id), "pencil");
                Type(popup, "Variable.Name", "到港距离");
                Tap(popup, "确定");
                Require(first.steps[0].text.EndsWith("{到港距离}") && second.steps[0].text.EndsWith("{距离}"),
                    "scope in rename");
                await capture("ScopedVariables");
                Preview(first.id);
                bool Listed(Variable v) => popup.GetComponentsInChildren<InputField>().Any(f => f.name == "Preview.Variable." + v.id);
                Require(Listed(here) && !Listed(there) && Listed(hero) && preview.SpeechText.EndsWith("1.5"),
                    "first preview scope");
                await UniTask.NextFrame();
                dialogue.FinishTyping();
                Advance();
                Require(Listed(there) && !Listed(here) && Listed(score) && preview.SpeechText.EndsWith("4.25"),
                    "crossing a subgraph boundary changes preview scope");
                Dismiss();
                EnterGroup("");
                Require(!sidebar.GetComponentsInChildren<RectTransform>().Any(t =>
                    t.name == "Variable." + there.id || t.name == "Variable." + here.id), "main hides locals");
                for (int i = 0; i < 11; ++i)
                    P.variables.Add(new Variable { id = "extra" + i, name = "计数" + i });
                PickVariable("选择变量", "", _ => { });
                Tap(Find<RectTransform>(popup, "Variable pages"), "next");
                Require(Find<RectTransform>(popup, "Variable picker").GetComponentsInChildren<Button>().Length == 1,
                    "second page of variable gallery");
                Dismiss();
                Debug.Log("CUBISC_SCOPED_VARIABLES_PASS local names, creation, references, gallery, search, pagination and preview");
            }
            try
            {
                group = "";
                Project = NewStory("灯塔 · 对白变体");
                var scene = N("scene");
                scene.title = "收到回音";
                scene.steps[0].speaker = "守塔人";
                scene.steps[0].text = "再等一会儿，";
                var fork = new Node { id = "signal", type = "Choice", title = "要发信号吗？", x = 382, y = 76 };
                fork.options.Add(new Option { id = "lamp", text = "点灯", target = scene.id });
                fork.options.Add(new Option { id = "wait", text = "等待", target = scene.id });
                N("start").next = fork.id;
                N("start").y = 76;
                scene.y = 384;
                N("end").x = 60;
                N("end").y = 384;
                P.nodes.Add(fork);
                baseline = EditSnapshot(P);
                undo.Clear(); redo.Clear();
                section = "vars";
                SelectOnly(fork.id);
                dirty = false;
                await CheckTypePicker(true);
                await CheckTypePicker(false);
                Debug.Log("CUBISC_VARIABLE_TYPES_PASS zh/en fixed captions and repeated selection");
                var hero = CreateVariable("name", "string", "小雨");
                var distance = CreateVariable("距离", "float", "1.5");
                Require(hero.stringDefault == "小雨" && distance.floatDefault == 1.5f, "typed defaults");
                Tap(detail, "Condition.Variable");
                Tap(popup, "Pick.Variable." + hero.id);
                Type(detail, "Operand." + hero.id, "小雨");
                Tap(detail, "选择后修改变量");
                Tap(popup, "Pick.Variable." + distance.id);
                Type(detail, "Operand." + distance.id, "-0.5");
                Require(fork.options[0].condition.op == "eq" && fork.options[0].effects[0].floatValue == -.5f, "choice test and effect");

                SelectOnly(scene.id);
                RefreshGraph();
                Tap(detail, "Insert.Placeholder", 1);
                Tap(popup, "Pick.Variable." + hero.id);
                var line = scene.steps[0];
                Require(line.text == "再等一会儿，{name}", "insert placeholder");
                Tap(detail, "Variant.Add");
                Tap(popup, "Pick.Choice." + fork.options[0].id);
                Tap(detail, "Condition.Variable");
                Tap(popup, "Pick.Variable." + distance.id);
                Type(detail, "Operand." + distance.id, "0.75");
                Type(detail, "Edit 变体台词", "{name}，看到光了吗？还有 {距离} 海里。");
                Tap(detail, "Variant.Add");
                Tap(popup, "Pick.Variable." + hero.id);
                var second = Find<RectTransform>(detail, "Variant.1");
                Type(second, "Operand." + hero.id, "小雨");
                Type(second, "Edit 变体台词", "别急，{name}。听见船笛了吗？");
                var first = line.variants[0];
                Tap(detail, "上移");
                Require(line.variants[1] == first, "raise priority");
                Tap(detail, "下移");
                Require(line.variants[0] == first, "lower priority");
                Tap(sidebar, "pencil");
                Type(popup, "Variable.Name", "领航员");
                Tap(popup, "确定");
                Require(line.text.Contains("{领航员}") && line.variants.All(x => x.text.Contains("{领航员}")), "rename placeholders");
                Require(ReferencesFor("var", hero.id).Count == 5 && ReferencesFor("var", distance.id).Count == 3,
                    "variable references");
                var issues = StoryGraph.Validate(P);
                Require(issues.Count == 0, string.Join(", ", issues));
                var run = new StoryRunner(P);
                run.Choose("lamp");
                Require(run.SpeechText == "小雨，看到光了吗？还有 1 海里。", "combined trigger");
                run = new StoryRunner(P);
                run.Choose("wait");
                Require(run.SpeechText == "别急，小雨。听见船笛了吗？", "variable-only trigger");

                dirty = false;
                if (status) status.text = "";
                var card = Find<RectTransform>(detail, "Variant.0");
                inspectorContent.anchoredPosition = new Vector2(0, Mathf.Max(0, -card.anchoredPosition.y - 157));
                await capture("TypedAuthoring");
                Debug.Log("CUBISC_TYPED_AUTHOR_PASS");
                await CheckLocalVariables();
            }
            finally
            {
                Dismiss();
                English = oldLanguage;
                Project = previous;
                baseline = before;
                undo.Clear(); undo.AddRange(savedUndo);
                redo.Clear(); redo.AddRange(savedRedo);
                section = previousSection;
                group = previousGroup;
                dirty = pending;
                pan = oldPan;
                zoom = oldZoom;
                SelectOnly(previousSelection);
                EditorPage();
            }
        }
    }
}
#endif
