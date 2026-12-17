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

        void VariableDialog(Variable existing = null)
        {
            var d = Dialog(T(existing == null ? "新建变量" : "重命名变量"), 532, 290);
            string type = existing?.type ?? "int";
            var name = Edit(d, existing?.DisplayName ?? "", 24, 64, 484, 41, null, L("变量名", "Variable name"));
            name.name = "Variable.Name";
            if (existing == null)
            {
                const float width = 156, height = 38, gap = 8, gutter = 36;
                var tabs = RectAt(d, "Types", 24, 118, 3 * width + 2 * gap, height);
                RectTransform selected = null;
                foreach (var key in new[] { "int", "float", "string" })
                {
                    // Hover/press tint belongs to the button. Only the selection layer changes.
                    RectTransform mark = null;
                    var btn = Btn(tabs, "", (width + gap) * tabs.childCount, 0, width, height, () =>
                    {
                        if (key == type) return;
                        selected.gameObject.SetActive(false);
                        type = key;
                        selected = mark;
                        selected.gameObject.SetActive(true);
                    });
                    btn.name = "Variable.Type." + key;
                    mark = Box(btn, 0, 0, width, height, "FFFFFF24", "rounded");
                    mark.name = "Selection";
                    Icon(mark, "check", 11, (height - 18) / 2, 18, Teal);
                    mark.gameObject.SetActive(key == type);
                    if (key == type) selected = mark;
                    Label(btn, TypeLabel(key), gutter, 0, width - 2 * gutter, height, 14, White, false, TextAnchor.MiddleCenter);
                }
            }
            else Label(d, L("重命名会同步更新对白、选项和子图中的占位符。",
                "Renaming updates placeholders in dialogue, choices and subgraphs."), 25, 117, 482, 40, 14, Muted, false, TextAnchor.MiddleLeft, true);
            var tip = Label(d, "", 25, 167, 482, 39, 14, Muted);
            void Explain(string value)
            {
                var token = "{" + (string.IsNullOrWhiteSpace(value) ? "name" : value.Trim()) + "}";
                tip.text = L($"在对白中输入 {token} 显示当前值。", $"Type {token} in dialogue to show the current value.");
            }
            Explain(name.text);
            name.onValueChanged.AddListener(Explain);
            Btn(d, T("取消"), 282, 226, 104, 40, Dismiss);
            Btn(d, T("确定"), 396, 226, 112, 40, () =>
            {
                var next = name.text.Trim();
                if (next.Length == 0 || next.Contains("{") || next.Contains("}") ||
                    P.variables.Any(v => v != existing && string.Equals(v.DisplayName, next, StringComparison.OrdinalIgnoreCase)))
                {
                    Notify(L("请输入唯一的变量名，不可含有花括号。", "Use a unique name without braces."), true);
                    return;
                }
                if (existing == null) P.variables.Add(new Variable { id = ID(), name = next, type = type });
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
            foreach (var v in P.variables)
            {
                var r = Box(list, 9, 53 + i++ * 132, 241, 122, Tile, "rounded");
                r.name = "Variable." + v.id;
                var badge = Box(r, 9, 8, 55, 27, Panel, "rounded");
                Label(badge, TypeLabel(v.type), 1, 0, 53, 27, 12, Muted, false, TextAnchor.MiddleCenter);
                var label = Label(r, v.DisplayName, 70, 5, 90, 33, 15, White, true);
                BindTip(label.rectTransform, v.DisplayName, "{" + v.DisplayName + "}", "variable");
                Btn(r, "", 166, 6, 30, 30, () => VariableDialog(v), "pencil", Panel);
                Btn(r, "", 202, 6, 30, 30, () => ConfirmRemoval("变量", v.DisplayName, ReferencesFor("var", v.id),
                    () => { P.variables.Remove(v); Commit(); }), "bin", Panel);

                bool numeric = v.type != "string";
                void FieldAt(string key, float left, int whole, float number, Action<int> setInt, Action<float> setFloat)
                {
                    float width = numeric ? 69 : 222;
                    Label(r, T(key), left, 40, width, 27, 12, Muted);
                    var input = VariableField(r, v.type, whole, number, v.stringDefault, left, 71, width,
                        setInt, setFloat, text => v.stringDefault = text);
                    input.name = key == "初始值" ? "Variable.Default" : key == "最小值" ? "Variable.Min" : "Variable.Max";
                }
                if (numeric) FieldAt("最小值", 9, v.min, v.floatMin, x => v.min = x, x => v.floatMin = x);
                FieldAt("初始值", numeric ? 86 : 9, v.@default, v.floatDefault, x => v.@default = x, x => v.floatDefault = x);
                if (numeric) FieldAt("最大值", 163, v.max, v.floatMax, x => v.max = x, x => v.floatMax = x);
            }
            if (i == 0) EmptyPanel(list, 110, "variable", L("无变量", "No variables"));
            SetHeight(list, i * 132 + 64);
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
            var select = Btn(list, Name(t.var), x + caption, y, width - caption, 36, () =>
            {
                var keys = P.variables.Select(v => v.id);
                if (optional != null) keys = keys.Prepend("");
                Pick(T("条件变量"), keys, key => SetOperand(t, key), Name);
            });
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
