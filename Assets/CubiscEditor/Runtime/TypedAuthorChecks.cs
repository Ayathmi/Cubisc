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
            var pending = dirty;
            var deadline = saveTime;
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
            Variable CreateVariable(string key, string type, string literal)
            {
                Tap(sidebar, "新建变量");
                Tap(popup, "Variable.Type." + type);
                Type(popup, "Variable.Name", key);
                Tap(popup, "确定");
                var v = P.variables.Single(item => item.name == key);
                Type(Find<RectTransform>(sidebar, "Variable." + v.id), "Variable.Default", literal);
                return v;
            }
            async UniTask CheckTypePicker(bool english)
            {
                English = english;
                EditorPage();
                Fit();
                Tap(sidebar, T("新建变量"));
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
            try
            {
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
                Tap(popup, VariableLabel(hero.id));
                Type(detail, "Operand." + hero.id, "小雨");
                Tap(detail, "选择后修改变量");
                Tap(popup, VariableLabel(distance.id));
                Type(detail, "Operand." + distance.id, "-0.5");
                Require(fork.options[0].condition.op == "eq" && fork.options[0].effects[0].floatValue == -.5f, "choice test and effect");

                SelectOnly(scene.id);
                RefreshGraph();
                Tap(detail, "Insert.Placeholder", 1);
                Tap(popup, VariableLabel(hero.id));
                var line = scene.steps[0];
                Require(line.text == "再等一会儿，{name}", "insert placeholder");
                Tap(detail, "Variant.Add");
                Tap(popup, "选项  ·  " + ChoiceName(fork, fork.options[0]));
                Tap(detail, "Condition.Variable");
                Tap(popup, VariableLabel(distance.id));
                Type(detail, "Operand." + distance.id, "0.75");
                Type(detail, "Edit 变体台词", "{name}，看到光了吗？还有 {距离} 海里。");
                Tap(detail, "Variant.Add");
                Tap(popup, "变量  ·  " + VariableLabel(hero.id));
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
                dirty = pending;
                saveTime = deadline;
                pan = oldPan;
                zoom = oldZoom;
                SelectOnly(previousSelection);
                EditorPage();
            }
        }
    }
}
#endif
