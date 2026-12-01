using Masar.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>
    /// The UI label (every <see cref="UIKit.Label"/>). Latin text draws exactly as uGUI's <see cref="Text"/>.
    /// Text with Arabic in it is shaped, wrapped and put in right-to-left order by <see cref="RtlLayout"/>, drawn
    /// with the Arabic font (which falls back to the Latin font for Latin letters and brackets), and its
    /// left/right alignment is mirrored, as Arabic reads from the right.
    /// <see cref="text"/> always gives back the text as it was set, in reading order.
    /// </summary>
    public sealed class MasarText : Text
    {
        private string _source = string.Empty;
        private bool _arabic;
        private bool _emitDisplay;
        private TextAnchor _authoredAlign, _appliedAlign;
        private bool _alignKnown;
        private Font _latinFont;
        private bool _inRtlScope, _scopeKnown;

        // What the display text was built for
        private string _builtSource;
        private float _builtWidth = float.NaN;
        private int _builtSize;
        private FontStyle _builtStyle;
        private bool _builtRich, _builtWrap;
        private Font _builtFont;
        private string _unwrapped;

        public override string text
        {
            get => _emitDisplay ? m_Text : _source;
            set
            {
                value = value ?? string.Empty;
                if (value == _source && _alignKnown) return;
                _source = value;
                _arabic = ArabicShaper.HasArabic(value);
                ApplyDirection();
                if (!_arabic) m_Text = value;
                _builtSource = null;
                SetVerticesDirty();
                SetLayoutDirty();
            }
        }

        /// <summary>Mirrors the alignment and picks the font for the text's direction. An alignment set since the last call is taken as the authored one.</summary>
        private void ApplyDirection()
        {
            if (!_alignKnown || alignment != _appliedAlign) _authoredAlign = alignment;
            _alignKnown = true;
            if (!_scopeKnown) { _inRtlScope = UIKit.IsRtl(transform); _scopeKnown = true; }
            // In a mirrored menu every label aligns from the right; elsewhere (the HUD) only Arabic text does
            bool rtl = _inRtlScope || (_arabic && (Bidi.FirstStrong(_source, true) ?? true));
            _appliedAlign = rtl ? Mirror(_authoredAlign) : _authoredAlign;
            if (alignment != _appliedAlign) alignment = _appliedAlign;

            var arabicFont = UIKit.ArabicFont;
            if (_arabic && arabicFont != null && font != arabicFont)
            {
                _latinFont = font;
                font = arabicFont;
            }
            else if (!_arabic && font == arabicFont && _latinFont != null) font = _latinFont;
        }

        private static TextAnchor Mirror(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.UpperLeft: return TextAnchor.UpperRight;
                case TextAnchor.UpperRight: return TextAnchor.UpperLeft;
                case TextAnchor.MiddleLeft: return TextAnchor.MiddleRight;
                case TextAnchor.MiddleRight: return TextAnchor.MiddleLeft;
                case TextAnchor.LowerLeft: return TextAnchor.LowerRight;
                case TextAnchor.LowerRight: return TextAnchor.LowerLeft;
                default: return a;
            }
        }

        /// <summary>Builds the display text for this box width if anything it depends on changed.</summary>
        private void EnsureDisplay(float width)
        {
            if (!_arabic || font == null) return;
            bool wrap = horizontalOverflow == HorizontalWrapMode.Wrap && width > 1f;
            if (_builtSource == _source && _builtSize == fontSize && _builtStyle == fontStyle && _builtRich == supportRichText &&
                _builtFont == font && _builtWrap == wrap && (!wrap || Mathf.Abs(_builtWidth - width) < 0.5f))
                return;
            _builtSource = _source; _builtSize = fontSize; _builtStyle = fontStyle; _builtRich = supportRichText;
            _builtFont = font; _builtWrap = wrap; _builtWidth = width;

            var settings = GetGenerationSettings(Vector2.zero);
            float ppu = pixelsPerUnit;
            System.Func<string, float> measure = s => cachedTextGeneratorForLayout.GetPreferredWidth(s, settings) / ppu;
            _unwrapped = RtlLayout.Build(_source, supportRichText, float.PositiveInfinity, null);
            // A margin of one unit: uGUI wraps again if a line is even slightly wider than the box, which would
            // break it from the wrong end
            m_Text = wrap ? RtlLayout.Build(_source, supportRichText, width - 1f, measure) : _unwrapped;
        }

        protected override void OnTransformParentChanged()
        {
            base.OnTransformParentChanged();
            _scopeKnown = false;
        }

        protected override void OnPopulateMesh(VertexHelper toFill)
        {
            EnsureDisplay(rectTransform.rect.width);
            _emitDisplay = true;
            try { base.OnPopulateMesh(toFill); }
            finally { _emitDisplay = false; }
        }

        public override float preferredWidth
        {
            get
            {
                if (!_arabic) return base.preferredWidth;
                EnsureDisplay(rectTransform.rect.width);
                var settings = GetGenerationSettings(Vector2.zero);
                return cachedTextGeneratorForLayout.GetPreferredWidth(_unwrapped ?? m_Text, settings) / pixelsPerUnit;
            }
        }

        public override float preferredHeight
        {
            get
            {
                if (_arabic) EnsureDisplay(GetPixelAdjustedRect().size.x);
                return base.preferredHeight;
            }
        }
    }
}
