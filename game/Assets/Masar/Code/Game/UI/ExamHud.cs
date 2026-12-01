using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>
    /// On-screen parts of a driving-school drive (M5-3, M5-4): the examiner's panel (what is being
    /// tested, time, faults), the current instruction with an arrow, a guidance line (practice), fault
    /// notices, and modal cards (briefings and results). Placed clear of the touch controls.
    /// </summary>
    public sealed class ExamHud : MonoBehaviour
    {
        Text _title, _sub, _status, _arrow, _instruction, _guidance, _notice;
        Image _noticeBg, _instructionBg;
        float _noticeUntil;
        RawImage _view;
        GameObject _viewFrame;

        public static readonly Color MinorColor = new Color(0.62f, 0.42f, 0.04f, 0.92f);
        public static readonly Color SeriousColor = new Color(0.58f, 0.06f, 0.06f, 0.92f);
        public static readonly Color GoodColor = new Color(0.08f, 0.42f, 0.20f, 0.92f);

        public static ExamHud Create(Transform parent)
        {
            var root = UIKit.Rect(parent, "ExamHud");
            UIKit.Anchor(root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var hud = root.gameObject.AddComponent<ExamHud>();

            // Examiner panel: left, under the performance overlay (it does not take touches, so it may overlap the steering zone)
            var panel = UIKit.Panel(root, "Examiner", new Color(0f, 0f, 0f, 0.55f));
            UIKit.Anchor(panel.rectTransform, new Vector2(0.01f, 0.48f), new Vector2(0.28f, 0.66f), Vector2.zero, Vector2.zero);
            UIKit.FollowReadingDirection(panel.transform);   // the panel stays on the left; its contents read from the right in Arabic
            panel.raycastTarget = false;
            var bar = UIKit.Panel(panel.transform, "Bar", UIKit.Brand);
            UIKit.Anchor(bar.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(6f, 0f));
            bar.raycastTarget = false;
            hud._title = UIKit.Label(panel.transform, "", 26, UIKit.Brand, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Anchor(hud._title.rectTransform, new Vector2(0f, 0.66f), Vector2.one, new Vector2(22f, 0f), new Vector2(-12f, -10f));
            hud._sub = UIKit.Label(panel.transform, "", 24, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Anchor(hud._sub.rectTransform, new Vector2(0f, 0.33f), new Vector2(1f, 0.70f), new Vector2(22f, 0f), new Vector2(-12f, 0f));
            hud._status = UIKit.Label(panel.transform, "", 22, UIKit.TextDim, TextAnchor.UpperLeft);
            hud._status.supportRichText = true;
            UIKit.Anchor(hud._status.rectTransform, Vector2.zero, new Vector2(1f, 0.36f), new Vector2(22f, 8f), new Vector2(-12f, 0f));

            // Instruction: top centre
            hud._instructionBg = UIKit.Panel(root, "Instruction", new Color(0.05f, 0.06f, 0.07f, 0.86f));
            // Below the top row (touch buttons, and the speed cluster in the touch layout)
            UIKit.Anchor(hud._instructionBg.rectTransform, new Vector2(0.31f, 0.725f), new Vector2(0.69f, 0.845f), Vector2.zero, Vector2.zero);
            UIKit.FollowReadingDirection(hud._instructionBg.transform);   // Arabic: the arrow comes first, on the right
            hud._instructionBg.raycastTarget = false;
            hud._arrow = UIKit.Label(hud._instructionBg.transform, "", 76, UIKit.Brand, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Anchor(hud._arrow.rectTransform, Vector2.zero, new Vector2(0.17f, 1f), Vector2.zero, Vector2.zero);
            hud._instruction = UIKit.Label(hud._instructionBg.transform, "", 28, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Anchor(hud._instruction.rectTransform, new Vector2(0.17f, 0f), Vector2.one, new Vector2(4f, 4f), new Vector2(-16f, -4f));
            hud._instructionBg.gameObject.SetActive(false);

            hud._guidance = UIKit.Label(root, "", 24, UIKit.Text, TextAnchor.UpperCenter, FontStyle.Bold);
            hud._guidance.supportRichText = true;
            UIKit.Anchor(hud._guidance.rectTransform, new Vector2(0.29f, 0.62f), new Vector2(0.71f, 0.72f), Vector2.zero, Vector2.zero);
            var sh = hud._guidance.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.9f); sh.effectDistance = new Vector2(2f, -2f);

            hud._noticeBg = UIKit.Panel(root, "Notice", MinorColor);
            UIKit.Anchor(hud._noticeBg.rectTransform, new Vector2(0.30f, 0.52f), new Vector2(0.70f, 0.61f), Vector2.zero, Vector2.zero);
            hud._noticeBg.raycastTarget = false;
            hud._notice = UIKit.Label(hud._noticeBg.transform, "", 24, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Anchor(hud._notice.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-12f, -4f));
            hud._noticeBg.gameObject.SetActive(false);
            return hud;
        }

        public void SetHeader(string title, string sub) { _title.text = title; _sub.text = sub; }
        public void SetStatus(string text) => _status.text = text;

        /// <summary>The examiner's instruction; null or empty hides it. Arrow: a glyph such as "←".</summary>
        public void SetInstruction(string arrow, string text)
        {
            bool on = !string.IsNullOrEmpty(text);
            if (_instructionBg.gameObject.activeSelf != on) _instructionBg.gameObject.SetActive(on);
            _arrow.text = arrow ?? "";
            _instruction.text = text ?? "";
        }

        public void SetGuidance(string text) => _guidance.text = text ?? "";

        public void Notice(string text, Color color, float seconds = 4f)
        {
            _notice.text = text;
            _noticeBg.color = color;
            _noticeBg.gameObject.SetActive(true);
            _noticeUntil = Time.unscaledTime + seconds;
        }

        /// <summary>The top-down parking view (render texture) on the right; null hides it.</summary>
        public void SetView(Texture tex)
        {
            if (_viewFrame == null && tex != null)
            {
                var frame = UIKit.Panel(transform, "ParkingView", new Color(0f, 0f, 0f, 0.7f));
                UIKit.Anchor(frame.rectTransform, new Vector2(0.80f, 0.38f), new Vector2(0.99f, 0.70f), Vector2.zero, Vector2.zero);
                frame.raycastTarget = false;
                _viewFrame = frame.gameObject;
                _view = new GameObject("View", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                _view.transform.SetParent(frame.transform, false);
                UIKit.Anchor(_view.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 34f), new Vector2(-6f, -6f));
                _view.raycastTarget = false;
                var cap = UIKit.Label(frame.transform, Loc.T("TOP VIEW"), 18, UIKit.TextDim, TextAnchor.LowerCenter, FontStyle.Bold);
                UIKit.Anchor(cap.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 6f), new Vector2(0f, 32f));
            }
            if (_viewFrame == null) return;
            bool on = tex != null;
            if (_viewFrame.activeSelf != on) _viewFrame.SetActive(on);
            if (on) _view.texture = tex;
        }

        void Update()
        {
            bool modal = UIKit.ModalCount > 0;
            if (_noticeBg.gameObject.activeSelf && (Time.unscaledTime > _noticeUntil || modal)) _noticeBg.gameObject.SetActive(false);
        }

        /// <summary>
        /// A modal card with a title, a body and buttons (the first is the main one). Returns its root:
        /// destroy it to close. The game is not paused by the card; callers decide.
        /// </summary>
        public static GameObject Card(Transform canvas, string title, string body, params (string label, Action action)[] buttons)
        {
            var (root, box) = UIKit.Modal(canvas, "ExamCard", new Vector2(0.22f, 0.14f), new Vector2(0.78f, 0.86f));
            var col = UIKit.Rect(box.transform, "Column");
            UIKit.Anchor(col, Vector2.zero, Vector2.one, new Vector2(40, 30), new Vector2(-40, -30));
            UIKit.VStack(col, 12, new RectOffset(0, 0, 0, 0));   // the column sets each child to its Size()
            UIKit.Size(UIKit.Label(col, title, 40, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold), 64);
            var line = UIKit.Panel(col, "Line", UIKit.Brand);
            UIKit.Size(line, 4);
            UIKit.ScrollColumn(col, "BodyScroll", out var content);
            UIKit.Size(content.parent.parent.GetComponent<RectTransform>(), 520);
            UIKit.VStack(content, 0, new RectOffset(0, 8, 8, 8));
            var text = UIKit.Label(content, body, 25, UIKit.Text, TextAnchor.UpperLeft);
            text.supportRichText = true;   // the column sizes it to its text
            var row = UIKit.Rect(col, "Buttons");
            UIKit.Size(row, 84);
            UIKit.HStack(row, 16);
            GameObject first = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                var (label, action) = buttons[i];
                var b = UIKit.Button(row, label, () => action?.Invoke(), 28, i == 0 ? UIKit.Accent : UIKit.ButtonColor);
                if (first == null) first = b.gameObject;
            }
            if (first != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first);
            return root.gameObject;
        }

        public static string Clock(float seconds)
        {
            int t = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{t / 60}:{t % 60:00}";
        }
    }
}
