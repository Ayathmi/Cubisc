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
            var field = Edit(parent, text, x, y, w - (multi ? 82 : 41), h, s =>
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
            if (multi)
            {
                var help = Btn(parent,"?",x+w-76,y,35,36,()=>
                {
                    var panel = Dialog(L("富文本语法","Rich text syntax"), 810, 610);
                    RichExamples(panel,24,68);
                },size:17);
                help.name = "Rich.Help";
                BindTip(help,L("富文本语法","Rich text syntax"),L("查看标签写法和显示效果。","See markup and its rendered result."),"variable");
            }
            BindTip(insert, L("插入变量", "Insert variable"),
                L("在光标处插入变量。也可直接输入 {name} 引用变量 name，输入 {{name}} 显示原文 {name}。",
                    "Insert at the caret or type {name} to use the value of name. Type {{name}} to display the literal {name}."), "variable");
        }

        // Outlines and checkpoints are single-line UGUI labels. Keep the editable source untouched.
        static string SpeechCaption(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.Contains("<")) return value;
            return System.Text.RegularExpressions.Regex.Replace(value.Replace("<br>", " "),
                @"</?(?:b|i|u|s|color|size|mark|cspace|smallcaps|lowercase|uppercase|sub|sup|align|font|font-weight|link|style|alpha|indent|line-height|voffset|rotate|width|nobr|noparse|material|mspace|space|pos|margin|sprite)(?:[= ][^<>]*)?>|<#[a-f0-9]{3,8}>",
                "", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }

        void RichExamples(RectTransform host, float x, float y)
        {
            Label(host,L("写法","Markup"),x,y,350,32,16,Teal,true);
            Label(host,L("显示效果","Result"),x+410,y,330,32,16,Teal,true);
            y+=42;
            foreach (var example in new[]{
                L("<b>重点</b>  <i>斜体</i>","<b>Bold</b>  <i>Italic</i>"),
                L("<color=#6BE1DF>海风</color>","<color=#6BE1DF>Wind</color>"),
                L("<size=125%>放大</size>","<size=125%>Larger</size>"),
                L("<u>下划线</u>  <s>划掉</s>","<u>Underline</u>  <s>Strike</s>"),
                L("<mark=#34878790>标记</mark>","<mark=#34878790>Mark</mark>"),
                L("<cspace=5>慢慢读</cspace>","<cspace=5>Spaced</cspace>"),
                L("第一行<br>第二行","First line<br>Second line")
            })
            {
                Box(host,x,y,760,1,Line);
                Label(host,example,x,y,394,52,16,White);
                var rect=RectAt(host,"Example",x+410,y+11,332,57);
                Cubisc.Presentation.DialogueTypeface.Body(rect,font,example,19,Color.white);
                y+=55;
            }
            Label(host,L("标签可嵌套使用，例如 <b>{name}</b>。逐字打印时，点击一次显示整句，再次点击继续。",
                "Nest tags such as <b>{name}</b>. Tap once to reveal the line, then again to continue."),
                x,y+17,756,68,15,Muted,false,TextAnchor.UpperLeft,true);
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
