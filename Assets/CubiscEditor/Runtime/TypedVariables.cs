using System;
using System.Globalization;
using System.Linq;
using Cubisc.Story;
using UnityEngine;
using UnityEngine.UI;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        static string TypeLabel(string type) => type switch
        {
            "string" => L("字符串", "String"),
            "float" => L("浮点数", "Float"),
            _ => L("整数", "Integer")
        };

        string VarType(string id) => P.variables.Find(v => v.id == id)?.type ?? "int";
        string VariableLabel(string id) => string.IsNullOrEmpty(id) ? T("选择变量") :
            VarName(id) + "  ·  " + TypeLabel(VarType(id));

        static string TypeIcon(string type) => type switch
        {
            "string" => "varString",
            "float" => "varFloat",
            _ => "varInt"
        };

        static string ScopeName(Variable variable) => string.IsNullOrEmpty(variable.ownerId)
            ? L("全局", "Global") : L("局部", "Local");

        void VariableDialog(Variable existing = null, Action<string> onCreated = null)
        {
            bool canChooseScope = existing == null && !string.IsNullOrEmpty(group);
            int extra = canChooseScope ? 52 : 0;
            var d = Dialog(T(existing == null ? "新建变量" : "重命名变量"), 532, 290 + extra);
            string type = existing?.type ?? "int";
            string owner = existing?.ownerId ?? "";
            var name = Edit(d, existing?.DisplayName ?? "", 24, 64, 484, 41, null, L("变量名", "Variable name"));
            name.name = "Variable.Name";
            void SelectionRow(string row, string prefix, float y, string[] keys, Func<string, string> caption, Action<string> select)
            {
                const float height = 38, gap = 8, gutter = 36;
                float width = (484 - (keys.Length - 1) * gap) / keys.Length;
                var tabs = RectAt(d, row, 24, y, 484, height);
                RectTransform selected = null;
                foreach (var key in keys)
                {
                    // Hover/press tint belongs to the button. Only the selection layer changes.
                    RectTransform mark = null;
                    var btn = Btn(tabs, "", (width + gap) * tabs.childCount, 0, width, height, () =>
                    {
                        if (selected == mark) return;
                        selected.gameObject.SetActive(false);
                        select(key);
                        selected = mark;
                        selected.gameObject.SetActive(true);
                    });
                    btn.name = prefix + key;
                    mark = Box(btn, 0, 0, width, height, "FFFFFF24", "rounded");
                    mark.name = "Selection";
                    Icon(mark, "check", 11, (height - 18) / 2, 18, Teal);
                    mark.gameObject.SetActive(key == keys[0]);
                    if (key == keys[0]) selected = mark;
                    if (row == "Types") Icon(btn, TypeIcon(key), width - 30, 10, 18);
                    Label(btn, caption(key), gutter, 0, width - 2 * gutter, height, 14, White, false, TextAnchor.MiddleCenter);
                }
            }
            if (existing == null)
            {
                SelectionRow("Types", "Variable.Type.", 118, new[] { "int", "float", "string" }, TypeLabel, key => type = key);
                if (canChooseScope)
                    SelectionRow("Scopes", "Variable.Scope.", 170, new[] { "Global", "Local" },
                        key => key == "Global" ? L("全局变量", "Global variable") : L("局部变量", "Local variable"),
                        key => owner = key == "Global" ? "" : group);
            }
            else Label(d, L("重命名会同步更新对白、选项和子图中的占位符。",
                "Renaming updates placeholders in dialogue, choices and subgraphs."), 25, 117, 482, 40, 14, Muted, false, TextAnchor.MiddleLeft, true);
            var tip = Label(d, "", 25, 167 + extra, 482, 39, 14, Muted);
            void Explain(string value)
            {
                var token = "{" + (string.IsNullOrWhiteSpace(value) ? "name" : value.Trim()) + "}";
                tip.text = L($"在对白中输入 {token} 显示当前值。", $"Type {token} in dialogue to show the current value.");
            }
            Explain(name.text);
            name.onValueChanged.AddListener(Explain);
            Btn(d, T("取消"), 282, 226 + extra, 104, 40, Dismiss);
            Btn(d, T("确定"), 396, 226 + extra, 112, 40, () =>
            {
                var next = name.text.Trim();
                if (!StoryGraph.CanName(P, owner, next, existing))
                {
                    Notify(L("变量名不能为空、重复或包含花括号。", "Use a unique, non-empty name without braces."), true);
                    return;
                }
                if (existing == null)
                {
                    var created = new Variable { id = ID(), name = next, type = type, ownerId = owner };
                    P.variables.Add(created);
                    onCreated?.Invoke(created.id);
                }
                else StoryGraph.RenameVariable(P, existing, next);
                Dismiss();
                Commit();
            }, null, Accent);
            name.ActivateInputField();
        }

        void Variables(RectTransform list)
        {
            Btn(list, T("新建变量"), 9, 0, 241, 40, () => VariableDialog(), "add", Accent);
            int i = 0;
            foreach (var v in P.variables.Where(v => StoryGraph.Visible(v, group)))
            {
                var r = Box(list, 9, 53 + i++ * 138, 241, 128, Tile, "rounded");
                r.name = "Variable." + v.id;
                var badge = Box(r, 9, 10, 36, 36, Panel, "rounded");
                Icon(badge, TypeIcon(v.type), 6, 6, 24, White);
                var label = Label(r, v.DisplayName, 54, 4, 108, 25, 15, White, true);
                Label(r, TypeLabel(v.type) + "  ·  " + ScopeName(v), 54, 28, 108, 20, 12, Muted);
                BindTip(label.rectTransform, v.DisplayName, "{" + v.DisplayName + "}", TypeIcon(v.type));
                Btn(r, "", 166, 12, 30, 30, () => VariableDialog(v), "pencil", Panel);
                Btn(r, "", 202, 12, 30, 30, () => ConfirmRemoval("变量", v.DisplayName, ReferencesFor("var", v.id),
                    () => { P.variables.Remove(v); Commit(); }), "bin", Panel);

                bool numeric = v.type != "string";
                void FieldAt(string key, float left, int whole, float number, Action<int> setInt, Action<float> setFloat)
                {
                    float width = numeric ? 69 : 222;
                    Label(r, T(key), left, 52, width, 26, 12, Muted);
                    var input = VariableField(r, v.type, whole, number, v.stringDefault, left, 81, width,
                        setInt, setFloat, text => v.stringDefault = text);
                    input.name = key == "初始值" ? "Variable.Default" : key == "最小值" ? "Variable.Min" : "Variable.Max";
                }
                if (numeric) FieldAt("最小值", 9, v.min, v.floatMin, x => v.min = x, x => v.floatMin = x);
                FieldAt("初始值", numeric ? 86 : 9, v.@default, v.floatDefault, x => v.@default = x, x => v.floatDefault = x);
                if (numeric) FieldAt("最大值", 163, v.max, v.floatMax, x => v.max = x, x => v.floatMax = x);
            }
            if (i == 0) EmptyPanel(list, 110, "variable", L("无变量", "No variables"));
            SetHeight(list, i * 138 + 64);
        }

        static string Literal(string type, int integer, float number, string literal) => type switch
        {
            "string" => literal ?? "",
            "float" => number.ToString("R", CultureInfo.InvariantCulture),
            _ => integer.ToString(CultureInfo.InvariantCulture)
        };
        string OperandText(Operand op)
        {
            var type = VarType(op.var);
            var text = Literal(type, op.value, op.floatValue, op.stringValue);
            return type == "string" ? "“" + text + "”" : text;
        }

        InputField VariableField(Transform parent, string type, int integer, float number, string literal, float x, float y,
            float width, Action<int> onInteger, Action<float> onFloat, Action<string> onString)
        {
            var value = Literal(type, integer, number, literal);
            var field = Edit(parent, value, x, y, width, 36, null, type == "string" ? L("空字符串", "Empty string") : "");
            if (type == "int") field.contentType = InputField.ContentType.IntegerNumber;
            field.onEndEdit.AddListener(text =>
            {
                if (text == value) return;
                if (type == "string") onString(text);
                else if (type == "float" && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number))
                {
                    onFloat(number);
                    text = number.ToString("R", CultureInfo.InvariantCulture);
                }
                else if (type == "int" && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer))
                {
                    onInteger(integer);
                    text = integer.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    field.SetTextWithoutNotify(value);
                    Notify(type == "float" ? L("请输入有限数值，例如 -1.25", "Enter a finite number such as -1.25") : T("需要整数"), true);
                    return;
                }
                field.SetTextWithoutNotify(value = text);
                Commit(false);
                DrawGraph();
            });
            return field;
        }

        void OperandField(Transform p, Operand op, float x, float y, float width)
        {
            var input = VariableField(p, VarType(op.var), op.value, op.floatValue, op.stringValue, x, y, width,
                n => op.value = n, f => op.floatValue = f, s => op.stringValue = s);
            input.name = "Operand." + op.var;
        }

        void SetOperand(Operand operand, string id)
        {
            var type = VarType(id);
            if (type != VarType(operand.var))
            {
                // Keep numeric values when switching a condition or assignment to a float.
                operand.floatValue = type == "float" ? operand.value : 0;
                operand.value = 0;
                operand.stringValue = "";
            }
            operand.var = id;
            if (operand is Test t && type == "string" && t.op != "ne") t.op = "eq";
        }

        float ConditionFields(RectTransform list, Test t, float x, float y, float width, string label, string optional = null)
        {
            const float caption = 87;
            Label(list, label, x, y, caption - 2, 36, 14, Muted);
            string Name(string key) => string.IsNullOrEmpty(key) ? optional ?? T("选择变量") : VariableLabel(key);
            var select = Btn(list, Name(t.var), x + caption, y, width - caption, 36,
                () => PickVariable(T("条件变量"), t.var, key => SetOperand(t, key), optional));
            select.name = "Condition.Variable";
            y += 42;
            if (string.IsNullOrEmpty(t.var)) return y;
            var ops = VarType(t.var) == "string" ? new[] { "eq", "ne" } : new[] { "gte", "gt", "lte", "lt", "eq", "ne" };
            Btn(list, CompareName(t.op), x, y, 110, 36, () => Pick(T("比较方式"), ops, key => t.op = key, CompareName));
            OperandField(list, t, x + 116, y, width - 116);
            return y + 42;
        }
    }
}
