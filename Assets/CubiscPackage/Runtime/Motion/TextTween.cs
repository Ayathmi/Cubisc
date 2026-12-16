using System;
using TMPro;
using UnityEngine;
using Tint = UnityEngine.Color;

namespace Cubisc.Motion
{
    public static partial class Tween
    {
        // TMP_Text is a Graphic. The same Color and Fade adapters also work on
        // TextMeshPro and TextMeshProUGUI, including TMP_InputField.textComponent.
        public static TweenHandle FaceColor(TMP_Text target, Tint to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Face, (Tint)target.faceColor, to, seconds, ease);

        public static TweenHandle OutlineColor(TMP_Text target, Tint to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Outline, (Tint)target.outlineColor, to, seconds, ease);

        public static TweenHandle OutlineWidth(TMP_Text target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.OutlineWidth, target.outlineWidth, to, seconds, ease);

        public static TweenHandle GlowColor(TMP_Text target, Tint to, float seconds, Ease ease = Ease.OutCubic)
        {
            var material = target.fontMaterial;
            if (!material || !material.HasProperty(ShaderUtilities.ID_GlowColor))
                throw new ArgumentException("The TMP material needs a glow-capable shader.", nameof(target));
            material.EnableKeyword(ShaderUtilities.Keyword_Glow);
            target.UpdateMeshPadding();
            return Property(target, Channel.Glow, material.GetColor(ShaderUtilities.ID_GlowColor), to, seconds, ease);
        }

        public static TweenHandle FontSize(TMP_Text target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.FontSize, target.fontSize, to, seconds, ease);

        public static TweenHandle CharacterSpacing(TMP_Text target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.CharacterSpacing, target.characterSpacing, to, seconds, ease);

        public static TweenHandle WordSpacing(TMP_Text target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.WordSpacing, target.wordSpacing, to, seconds, ease);

        public static TweenHandle LineSpacing(TMP_Text target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.LineSpacing, target.lineSpacing, to, seconds, ease);

        public static TweenHandle ParagraphSpacing(TMP_Text target, float to, float seconds, Ease ease = Ease.OutCubic)
            => Scalar(target, Channel.ParagraphSpacing, target.paragraphSpacing, to, seconds, ease);

        public static TweenHandle Margin(TMP_Text target, Vector4 to, float seconds, Ease ease = Ease.OutCubic)
            => Property(target, Channel.Margin, target.margin, to, seconds, ease);

        public static TweenHandle VisibleCharacters(TMP_Text target, int to, float seconds, Ease ease = Ease.Linear)
        {
            target.ForceMeshUpdate(true);
            int total = target.textInfo.characterCount;
            return Scalar(target, Channel.Visible, Math.Min(target.maxVisibleCharacters, total),
                Mathf.Clamp(to, 0, total), seconds, ease);
        }

        /// <summary>Reveals TMP's parsed character stream. No substring allocation or broken rich text tags.</summary>
        public static TweenHandle Text(TMP_Text target, string text, float seconds, Ease ease = Ease.Linear)
        {
            TweenPool.Nonnegative(seconds);
            target.SetText(text ?? string.Empty);
            target.maxVisibleCharacters = int.MaxValue;
            target.ForceMeshUpdate(true, true);
            int count = target.textInfo.characterCount;
            var tween = Scalar(target, Channel.Reveal, 0, count, seconds, ease);
            target.maxVisibleCharacters = 0;
            return tween;
        }

        /// <summary>Integer counter, including the full signed Int32 range.</summary>
        public static TweenHandle Counter(TMP_Text target, int from, int to, float seconds, Ease ease = Ease.Linear)
        {
            if (!target) throw new ArgumentNullException(nameof(target));
            var tween = Shared.Start(new TweenPool.Slot
            {
                Target = target, Channel = Channel.Counter, Duration = seconds, Ease = ease,
                StartNumber = from, EndNumber = to
            });
            target.maxVisibleCharacters = int.MaxValue;
            return tween.Seek(0);
        }

        /// <summary>Uses TMP's cached numeric format, for example "{0:0.00} s".</summary>
        public static TweenHandle Number(TMP_Text target, string format, float from, float to,
            float seconds, Ease ease = Ease.Linear)
        {
            if (!target) throw new ArgumentNullException(nameof(target));
            var tween = Shared.Start(new TweenPool.Slot
            {
                Target = target, Channel = Channel.Number, Duration = seconds, Ease = ease,
                From = new Vector4(from, 0), To = new Vector4(to, 0),
                Format = format ?? throw new ArgumentNullException(nameof(format))
            });
            target.maxVisibleCharacters = int.MaxValue;
            return tween.Seek(0);
        }

        /// <summary>Create and reserve the per-text geometry adapter while loading the UI.</summary>
        public static TweenGlyphs Glyphs(TMP_Text target, int capacity = 128)
        {
            if (!target) throw new ArgumentNullException(nameof(target));
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (!target.TryGetComponent<TweenGlyphs>(out var glyphs))
                glyphs = target.gameObject.AddComponent<TweenGlyphs>();
            glyphs.Prepare(target, capacity);
            return glyphs;
        }
    }

    public sealed partial class TweenPool
    {
        readonly char[] digits = new char[11];

        void WriteInteger(TMP_Text text, int number)
        {
            long n = number < 0 ? -(long)number : number;
            int offset = digits.Length;
            do
            {
                digits[--offset] = (char)('0' + (int)(n % 10));
                n /= 10;
            } while (n != 0);
            if (number < 0) digits[--offset] = '-';
            text.SetText(digits, offset, digits.Length - offset);
        }

        void WriteText(in Slot slot, Vector4 value, float t)
        {
            if (slot.Channel >= Channel.GlyphMove)
            {
                ((TweenGlyphs)slot.Target).Write(slot.Glyph, slot.Channel, value);
                return;
            }
            var text = (TMP_Text)slot.Target;
            switch (slot.Channel)
            {
                case Channel.Face: text.faceColor = (Tint)value; break;
                case Channel.Outline: text.outlineColor = (Tint)value; break;
                case Channel.OutlineWidth: text.outlineWidth = Mathf.Clamp01(value.x); break;
                case Channel.Glow: text.fontMaterial.SetColor(ShaderUtilities.ID_GlowColor, value); break;
                case Channel.FontSize: text.fontSize = Mathf.Max(.01f, value.x); break;
                case Channel.CharacterSpacing: text.characterSpacing = value.x; break;
                case Channel.WordSpacing: text.wordSpacing = value.x; break;
                case Channel.LineSpacing: text.lineSpacing = value.x; break;
                case Channel.ParagraphSpacing: text.paragraphSpacing = value.x; break;
                case Channel.Margin: text.margin = value; break;
                case Channel.Visible: text.maxVisibleCharacters = Mathf.Max(0, Mathf.RoundToInt(value.x)); break;
                case Channel.Reveal:
                    text.maxVisibleCharacters = t >= 1 ? int.MaxValue : Mathf.Max(0, Mathf.FloorToInt(value.x));
                    break;
                case Channel.Counter:
                    var v = slot.StartNumber + ((double)slot.EndNumber - slot.StartNumber) * t;
                    WriteInteger(text, (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Math.Round(v))));
                    break;
                case Channel.Number: text.SetText(slot.Format, value.x); break;
            }
        }
    }
}
