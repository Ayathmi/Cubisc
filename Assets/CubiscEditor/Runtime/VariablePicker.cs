using System;
using System.Linq;
using Cubisc.Story;
using UnityEngine;
using Node = Cubisc.Story.Node;

namespace Cubisc.Studio
{
    public sealed partial class StudioApp
    {
        static string InitialValue(Variable v) =>
            Literal(v.type, v.@default, v.floatDefault, v.stringDefault);

        // Variant triggers can offer connected choices as well as variables in one gallery.
        void PickVariable(string title, string selectedId, Action<string> apply, string clear = null,
            Node trigger = null, Action<Node, Option> applyChoice = null)
        {
            var dialog = Dialog(title, 856, 652);
            var hint = trigger == null
                ? L("搜索变量名称、类型、初始值或 ID", "Search by name, type, initial value or ID")
                : L("搜索前置选项或变量", "Search previous choices or variables");
            var search = SearchBox(dialog, "", hint, 22, 66, clear == null ? 656 : 507, 38);
            search.name = "Variable.Search";
            Btn(dialog, T("新建变量"), clear == null ? 689 : 540, 66, clear == null ? 145 : 139, 38,
                () => VariableDialog(onCreated: apply), "add");
            void Select(string id)
            {
                Dismiss();
                apply(id);
                Commit();
            }
            if (clear != null) Btn(dialog, clear, 689, 66, 145, 38, () => Select(""), "close");

            var grid = RectAt(dialog, "Variable picker", 22, 120, 812, 469);
            var footer = RectAt(dialog, "Variable pages", 22, 600, 812, 34);
            var visible = P.variables.Where(v => StoryGraph.Visible(v, group)).ToArray();
            var choices = trigger == null ? Array.Empty<(Node source, Option option)>() : IncomingChoices(trigger).ToArray();
            const int pageSize = 12;
            int pageIndex = Math.Max(0, Array.FindIndex(visible, v => v.id == selectedId)) / pageSize;
            void Draw()
            {
                ClearHints();
                Clear(grid);
                Clear(footer);
                string query = search.text.Trim();
                bool Match(string value) => value?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                var options = query == "" ? choices : choices.Where(c => Match(ChoiceName(c.source, c.option))).ToArray();
                var variables = query == "" ? visible : visible.Where(v => Match(v.DisplayName) || Match(v.id)
                    || Match(TypeLabel(v.type)) || Match(ScopeName(v)) || Match(InitialValue(v))).ToArray();
                int total = variables.Length + options.Length;
                if (total == 0)
                {
                    EmptyPanel(grid, 155, "variable", query.Length == 0
                        ? L("无变量", "No variables") : L("无匹配结果", "No matches"));
                    return;
                }
                int pages = (total + pageSize - 1) / pageSize;
                pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);
                int first = pageIndex * pageSize;
                for (int row = 0; row < pageSize && first + row < total; ++row)
                {
                    float x = row % 4 * 205, y = row / 4 * 158;
                    int index = first + row;
                    if (index < options.Length)
                    {
                        var (source, option) = options[index];
                        var button = Btn(grid, "", x, y, 196, 149, () =>
                        {
                            Dismiss();
                            applyChoice(source, option);
                            Commit();
                        });
                        button.name = "Pick.Choice." + option.id;
                        var art = Box(button, 6, 6, 184, 108, Field, "rounded");
                        Icon(art, "branch", 12, 10, 23, White);
                        Label(art, L("前置选项", "Previous choice"), 44, 8, 130, 28, 13, Muted);
                        Label(art, option.text, 12, 39, 160, 58, 16, White, true, TextAnchor.MiddleCenter, true);
                        Label(button, Title(source), 12, 115, 172, 33, 14);
                        BindTip(button, Title(source), ChoiceName(source, option), "branch");
                        continue;
                    }

                    var v = variables[index - options.Length];
                    bool selected = v.id == selectedId;
                    var card = Btn(grid, "", x, y, 196, 149, () => Select(v.id), null, selected ? Accent : Tile);
                    card.name = "Pick.Variable." + v.id;
                    var tile = Box(card, 6, 6, 184, 108, Field, "rounded");
                    Icon(tile, TypeIcon(v.type), 11, 9, 24, White);
                    Label(tile, TypeLabel(v.type), 43, 8, 68, 26, 13, Muted);
                    Label(tile, ScopeName(v), 110, 8, 62, 26, 12, Muted, false, TextAnchor.MiddleRight);
                    string value = InitialValue(v);
                    if (v.type == "string") value = "“" + value + "”";
                    Label(tile, value, 10, 37, 164, 36, 20, White, true, TextAnchor.MiddleCenter);
                    string bounds = v.type == "string" ? "" : "   " +
                        Literal(v.type, v.min, v.floatMin, "") + " – " + Literal(v.type, v.max, v.floatMax, "");
                    Label(tile, T("初始值") + bounds, 6, 74, 172, 24, 12, Muted, false, TextAnchor.MiddleCenter);
                    Label(card, v.DisplayName, 12, 115, selected ? 148 : 172, 33, 14);
                    if (selected) Icon(card, "check", 166, 122, 18, Teal);
                    BindTip(card, v.DisplayName, T("初始值") + "  " + value + "\n{" + v.DisplayName + "}", TypeIcon(v.type));
                }
                string count = L("变量  ", "Variables  ") + variables.Length;
                if (trigger != null) count = L("选项  ", "Choices  ") + options.Length + "     /     " + count;
                Label(footer, count, 2, 0, 512, 34, 14, Muted);
                if (pages == 1) return;
                Btn(footer, "", 627, 0, 38, 34, () => { if (pageIndex > 0) { --pageIndex; Draw(); } }, "back");
                Label(footer, (pageIndex + 1) + " / " + pages, 666, 0, 107, 34, 14, White, false, TextAnchor.MiddleCenter);
                Btn(footer, "", 774, 0, 38, 34, () => { if (pageIndex + 1 < pages) { ++pageIndex; Draw(); } }, "next");
            }
            Draw();
            search.onValueChanged.AddListener(_ => { pageIndex = 0; Draw(); });
        }
    }
}
