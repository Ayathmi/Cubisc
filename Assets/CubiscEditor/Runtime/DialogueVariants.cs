using System;
using System.Collections.Generic;
using System.Linq;
using Cubisc.Story;
using UnityEngine;
using Node = Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        // uGUI clears the caret on blur immediately after onEndEdit. Save the insertion point
        // there, so the variable picker also works in the middle of a line.
        void StoryField(RectTransform parent, string text, string hint, float x, float y, float w, float h,
            Action<string> apply, bool multi = false)
        {
            int cursor = text?.Length ?? 0;
            var field = Edit(parent, text, x, y, w - 41, h, s =>
            {
                apply(s);
                Commit(false);
                DrawGraph();
            }, hint, multi);
            field.onEndEdit.AddListener(value => cursor = Mathf.Clamp(field.caretPosition, 0, value.Length));
            var insert = Btn(parent, "", x + w - 35, y, 35, 36, () =>
                Pick(L("插入变量", "Insert variable"), P.variables.Select(v => v.id),
                    id => apply(field.text.Insert(cursor, "{" + VarName(id) + "}")), VariableLabel), "variable");
            insert.name = "Insert.Placeholder";
            BindTip(insert, L("插入变量", "Insert variable"),
                L("在光标处插入变量。也可直接输入 {name} 引用变量 name，输入 {{name}} 显示原文 {name}。",
                    "Insert at the caret or type {name} to use the value of name. Type {{name}} to display the literal {name}."), "variable");
        }

        IEnumerable<(Node source, Option option)> IncomingChoices(Node block) =>
            from source in P.nodes
            where source.type == "Choice"
            from option in source.options
            where option.target == block.id
            select (source, option);

        string ChoiceName(Node source, Option option) =>
            Title(source) + " / " + (source.options.IndexOf(option) + 1) + ". " + option.text;

        void AddVariant(Node block, Step line, float top)
        {
            var entries = new List<(string, Action)>();
            void Add(DialogueVariant variant)
            {
                variant.id = ID();
                variant.text = line.text;
                line.variants.Add(variant);
                commandOffset = Math.Max(0, top - 36);
                Commit();
            }
            foreach (var (source, option) in IncomingChoices(block))
                entries.Add((L("选项", "Choice") + "  ·  " + ChoiceName(source, option),
                    () => Add(new DialogueVariant { nodeId = source.id, optionId = option.id })));
            foreach (var variable in P.variables)
                entries.Add((L("变量", "Variable") + "  ·  " + VariableLabel(variable.id), () =>
                {
                    var variant = new DialogueVariant();
                    SetOperand(variant.condition, variable.id);
                    Add(variant);
                }));
            if (entries.Count == 0)
            {
                Notify(L("先将选择分支的选项连到此段落，或新建一个剧情变量。",
                    "Connect a choice to this block or create a story variable first."));
                return;
            }
            Menu(L("选择触发条件", "Choose a trigger"), entries);
        }

        void VariantOption(Node block, DialogueVariant rule)
        {
            var entries = new List<(string, Action)>();
            if (!string.IsNullOrEmpty(rule.condition.var))
                entries.Add((L("不限选项", "Any choice"), () => { rule.nodeId = rule.optionId = ""; Commit(); }));
            foreach (var (source, option) in IncomingChoices(block))
                entries.Add((ChoiceName(source, option), () => { rule.nodeId = source.id; rule.optionId = option.id; Commit(); }));
            if (entries.Count == 0 || (entries.Count == 1 && string.IsNullOrEmpty(rule.optionId) && !string.IsNullOrEmpty(rule.condition.var)))
            {
                Notify(L("此段落没有直接连入的选项。", "No choice leads directly to this block."));
                return;
            }
            Menu(L("前一节点的选项", "Previous choice"), entries);
        }

        float DialogueVariants(Node block, Step line, RectTransform list, float x, float y, float w)
        {
            const string card = "292929";
            var rules = line.variants;
            var help = L("从上到下采用第一条满足条件的变体。选项和变量同时设置时需全部满足。都不满足则使用原台词。",
                "The first matching rule wins. If both a choice and a variable are set, both must match. Otherwise the original line is the fallback.");
            if (rules.Count > 0)
            {
                Label(list, L("按顺序匹配，未命中时使用原台词", "First match wins. Default is the original line."),
                    x, y, w, 30, 13, Muted);
                y += 35;
            }
            for (int i = 0; i < rules.Count; i++)
            {
                var index = i;
                var rule = rules[i];
                var test = rule.condition;
                bool hasOption = !string.IsNullOrEmpty(rule.optionId);
                var source = hasOption ? N(rule.nodeId) : null;
                var option = source?.options.Find(o => o.id == rule.optionId && o.target == block.id);
                float height = string.IsNullOrEmpty(test.var) ? 222 : 264;
                float top = y;
                var r = Box(list, x, y, w, height, card, "rounded");
                r.name = "Variant." + i;
                y += height + 8;
                var title = Label(r, L($"变体  {i + 1}", $"Variant  {i + 1}"), 10, 6, w - 128, 32, 14, White, true);
                BindTip(title.rectTransform, title.text, help, "branch");
                void Move(int delta)
                {
                    var other = rules[index + delta];
                    rules[index] = other;
                    rules[index + delta] = rule;
                    float distance = string.IsNullOrEmpty(other.condition.var) ? 230 : 272;
                    commandOffset = Mathf.Max(0, top + delta * distance - 34);
                    Commit();
                }
                if (i > 0) Btn(r, T("上移"), w - 143, 6, 46, 32, () => Move(-1));
                if (i + 1 < rules.Count) Btn(r, L("下移", "Down"), w - 92, 6, 46, 32, () => Move(1));
                Btn(r, "", w - 41, 6, 33, 32, () => { rules.Remove(rule); Commit(); }, "bin");
                Label(r, L("前置选项", "Choice"), 8, 44, 84, 36, 14, Muted);
                string label = !hasOption ? L("不限选项", "Any choice") : option != null ?
                    ChoiceName(source, option) : L("选项已断开", "Choice disconnected");
                var button = Btn(r, label, 95, 44, w - 103, 36, () => VariantOption(block, rule),
                    null, Tile, hasOption && option == null ? Warn : White);
                button.name = "Variant.Choice";
                BindTip(button, L("前一节点的选项", "Previous choice"), help, "branch");
                var textTop = ConditionFields(r, test, 8, 86, w - 16, L("变量条件", "Variable"),
                    hasOption ? L("不限变量", "Any value") : null);
                StoryField(r, rule.text, L("变体台词", "Variant text"), 8, textTop, w - 16, 84,
                    text => { rule.text = text; rule.textId = ""; }, true);
            }
            float next = y;
            var add = Btn(list, L("添加变体", "Add variant"), x, y, w, 35, () => AddVariant(block, line, next), "add");
            add.name = "Variant.Add";
            BindTip(add, L("添加变体", "Add variant"), help, "branch");
            return y + 42;
        }
    }
}
