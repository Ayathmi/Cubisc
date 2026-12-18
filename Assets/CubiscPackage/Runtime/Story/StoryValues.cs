using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Cubisc.Story
{
    public sealed partial class StoryRunner
    {
        readonly VariableSet live = new VariableSet();
        readonly VariableNames names = new VariableNames();
        public Dictionary<string, int> Values => live.Integers;
        public IReadOnlyDictionary<string, float> FloatValues => live.Floats;
        public IReadOnlyDictionary<string, string> StringValues => live.Strings;

        public string ValueText(string id) => id != null && declarations.TryGetValue(id, out var v) &&
            StoryGraph.Visible(v, Current?.parent) ? live.Display(v) : "";

        /// <summary>Edit a rehearsal value. Keep string content verbatim and use a decimal point for floats.</summary>
        public bool TrySetValue(string id, string text)
        {
            if (id == null || !declarations.TryGetValue(id, out var v) || text == null ||
                !StoryGraph.Visible(v, Current?.parent)) return false;
            var effect = new Effect { op = "Set", var = id };
            switch (v.type)
            {
                case "int":
                    if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out effect.value))
                        return false;
                    break;
                case "float":
                    if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out effect.floatValue) ||
                        !StoryValidation.Finite(effect.floatValue)) return false;
                    break;
                case "string": effect.stringValue = text; break;
            }
            try
            {
                Apply(live, effect.op, effect);
                if (Step?.op == "Say")
                {
                    Speak(Step);
                    Portraits.SetFocus(Focus);
                }
                RefreshOptions();
                return true;
            }
            catch (InvalidOperationException ex) { Error = ex.Message; return false; }
        }

        void Apply(VariableSet values, string op, Operand source)
        {
            string id = source.var;
            if (string.IsNullOrEmpty(id) || !declarations.TryGetValue(id, out var d))
                throw new InvalidOperationException("变量未定义 " + id);
            if (!StoryGraph.Visible(d, Current?.parent))
                throw new InvalidOperationException("无法使用其他子图的局部变量 " + d.DisplayName);
            if (op != "Set" && op != "Add") throw new InvalidOperationException("未知变量操作 " + op);
            bool add = op == "Add";
            switch (d.type)
            {
                case "int":
                    long raw = (long)source.value + (add ? values.Integers[id] : 0);
                    values.Integers[id] = (int)Math.Max(d.min, Math.Min(raw, d.max));
                    break;
                case "float":
                    if (!StoryValidation.Finite(source.floatValue)) throw new InvalidOperationException("浮点值必须为有限数");
                    double number = (double)source.floatValue + (add ? values.Floats[id] : 0);
                    values.Floats[id] = (float)Math.Max(d.floatMin, Math.Min(number, d.floatMax));
                    break;
                case "string":
                    if (source.stringValue == null) throw new InvalidOperationException("字符串不能为 null");
                    values.Strings[id] = add ? values.Strings[id] + source.stringValue : source.stringValue;
                    break;
            }
        }

        bool Evaluate(Test test, VariableSet values, Node owner)
        {
            string id = test?.var;
            if (!string.IsNullOrEmpty(id) && declarations.TryGetValue(id, out var declaration))
            {
                if (!StoryGraph.Visible(declaration, owner.parent))
                    throw new InvalidOperationException("无法使用其他子图的局部变量 " + declaration.DisplayName);
                if (values.Integers.TryGetValue(id, out int i)) return StoryValidation.Compare(i, test.op, test.value);
                if (values.Floats.TryGetValue(id, out float f))
                {
                    if (!StoryValidation.Finite(test.floatValue)) throw new InvalidOperationException("浮点值必须为有限数");
                    return StoryValidation.Compare(f, test.op, test.floatValue);
                }
                if (values.Strings.TryGetValue(id, out string s)) return StoryValidation.Compare(s, test.op, test.stringValue);
            }
            throw new InvalidOperationException("变量未定义 " + id);
        }

        // Option effects and loading use a separate set until the entire operation succeeds.
        sealed class VariableSet
        {
            internal readonly Dictionary<string, int> Integers = new Dictionary<string, int>(StringComparer.Ordinal);
            internal readonly Dictionary<string, float> Floats = new Dictionary<string, float>(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> Strings = new Dictionary<string, string>(StringComparer.Ordinal);

            internal void CopyFrom(VariableSet other)
            {
                foreach (var pair in other.Integers) Integers[pair.Key] = pair.Value;
                foreach (var pair in other.Floats) Floats[pair.Key] = pair.Value;
                foreach (var pair in other.Strings) Strings[pair.Key] = pair.Value;
            }

            internal void Initialize(Variable v)
            {
                switch (v.type)
                {
                    case "int": Integers.Add(v.id, v.@default); break;
                    case "float": Floats.Add(v.id, v.floatDefault); break;
                    case "string": Strings.Add(v.id, v.stringDefault); break;
                }
            }

            internal string Display(Variable v)
            {
                switch (v.type)
                {
                    case "int": return Integers[v.id].ToString(CultureInfo.InvariantCulture);
                    case "float": return Floats[v.id].ToString(CultureInfo.InvariantCulture);
                    default: return Strings[v.id];
                }
            }

            internal JToken Capture(Variable v)
            {
                switch (v.type)
                {
                    case "int": return Integers[v.id];
                    case "float": return Floats[v.id];
                    default: return Strings[v.id];
                }
            }

            // Both current variables and frozen speech bindings use the same typed schema.
            internal static string Read(Variable v, JToken token, VariableSet target = null)
            {
                switch (v.type)
                {
                    case "int":
                        long i = Number(token);
                        if (i < v.min || i > v.max) break;
                        target?.Integers.Add(v.id, (int)i);
                        return i.ToString(CultureInfo.InvariantCulture);
                    case "float":
                        if ((token?.Type != JTokenType.Float && token?.Type != JTokenType.Integer) ||
                            !float.TryParse(token.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ||
                            !StoryValidation.Finite(f) || f < v.floatMin || f > v.floatMax) break;
                        target?.Floats.Add(v.id, f);
                        return f.ToString(CultureInfo.InvariantCulture);
                    case "string":
                        string s = Text(token);
                        target?.Strings.Add(v.id, s);
                        return s;
                }
                throw new InvalidDataException("变量超出范围 " + v.id);
            }
        }
    }
}
