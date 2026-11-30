using System;
using System.Collections.Generic;
using Masar.Game.School;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>
    /// The theory course and test (M5-2). Study: the questions of one topic, with the right answer,
    /// an explanation and the article of the Traffic Law after each. Test: 20 questions drawn across
    /// the topics, no feedback until the end, then the score and a review of every answer.
    /// Keys 1–4 pick an answer; Enter presses the selected button.
    /// </summary>
    public sealed class TheoryPanel : MonoBehaviour
    {
        enum Mode { Topics, Study, Test, Result, Review }

        Mode _mode;
        Action _onClose;
        RectTransform _body;
        TheoryTest _test;
        List<TheoryQuestion> _study;
        TheoryTopic _topic;
        int _index, _studyRight;
        int _chosen = -1;
        bool _revealed;
        readonly List<Button> _answers = new List<Button>();
        Button _next;
        Text _feedback;

        public static TheoryPanel Create(Transform parent, bool test, Action onClose)
        {
            var (root, box) = UIKit.Modal(parent, "TheoryPanel", new Vector2(0.06f, 0.05f), new Vector2(0.94f, 0.95f));
            var p = root.gameObject.AddComponent<TheoryPanel>();
            p._onClose = onClose;
            p._body = UIKit.Rect(box.transform, "Body");
            UIKit.Anchor(p._body, Vector2.zero, Vector2.one, new Vector2(48, 36), new Vector2(-48, -36));
            if (test) p.StartTest(); else p.ShowTopics();
            return p;
        }

        void Clear()
        {
            foreach (Transform c in _body) Destroy(c.gameObject);
            _answers.Clear();
            _next = null; _feedback = null;
        }

        RectTransform Column(float spacing = 14f)
        {
            var col = UIKit.Rect(_body, "Column");
            UIKit.Anchor(col, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UIKit.VStack(col, spacing, new RectOffset(0, 0, 0, 0));   // the column sets each child to its Size() or its text
            return col;
        }

        void Header(RectTransform col, string kicker, string title)
        {
            UIKit.Size(UIKit.Label(col, kicker, 22, UIKit.Brand, TextAnchor.LowerLeft, FontStyle.Bold), 30);
            UIKit.Label(col, title, 40, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold);   // as tall as its text (long questions wrap)
        }

        // ------------------------------------------------------------------ study

        void ShowTopics()
        {
            _mode = Mode.Topics;
            Clear();
            var col = Column(10f);
            Header(col, "THEORY COURSE", "Study the rules by topic");
            UIKit.Size(UIKit.Label(col, $"{TheoryBank.All.Length} questions written for MASAR from the Saudi Traffic Law. After each answer you see the rule and the article it comes from.", 24, UIKit.TextDim, TextAnchor.UpperLeft), 64);
            var grid = UIKit.Rect(col, "Topics");
            UIKit.Size(grid, 640);
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(740, 112);
            g.spacing = new Vector2(20, 14);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 2;
            GameObject first = null;
            foreach (TheoryTopic t in Enum.GetValues(typeof(TheoryTopic)))
            {
                var topic = t;
                int n = TheoryBank.OfTopic(t).Count;
                var b = UIKit.Button(grid, $"{TheoryBank.TopicTitle(t)}\n<size=20>{n} questions</size>", () => StartStudy(topic), 28);
                UIKit.ButtonLabel(b).supportRichText = true;
                if (first == null) first = b.gameObject;
            }
            var row = UIKit.Rect(col, "Buttons");
            UIKit.Size(row, 80);
            UIKit.HStack(row, 16);
            UIKit.Button(row, "Take the theory test", StartTest, 28, UIKit.Accent);
            UIKit.Button(row, "Close", () => _onClose?.Invoke(), 28);
            Select(first);
        }

        internal void StartStudy(TheoryTopic t)
        {
            _topic = t;
            _study = TheoryBank.OfTopic(t);
            _index = 0; _studyRight = 0;
            _mode = Mode.Study;
            ShowQuestion();
        }

        // ------------------------------------------------------------------ test

        void StartTest()
        {
            _test = TheoryBank.Draw(Environment.TickCount);
            _index = 0;
            _mode = Mode.Test;
            ShowQuestion();
        }

        TheoryQuestion CurrentQuestion => _mode == Mode.Study ? _study[_index] : _test.Items[_index].Question;
        string Shown(int i) => _mode == Mode.Study ? _study[_index].Options[_studyOrder[i]] : _test.Items[_index].Shown(i);
        int CorrectShown => _mode == Mode.Study ? Array.IndexOf(_studyOrder, 0) : _test.Items[_index].CorrectShown;
        int[] _studyOrder;

        void ShowQuestion()
        {
            Clear();
            _chosen = -1; _revealed = false;
            var q = CurrentQuestion;
            int count = _mode == Mode.Study ? _study.Count : _test.Items.Count;
            if (_mode == Mode.Study)
            {
                _studyOrder = new int[q.Options.Length];
                for (int i = 0; i < _studyOrder.Length; i++) _studyOrder[i] = i;
                TheoryBank.Shuffle(_studyOrder, new System.Random(q.Id.GetHashCode() ^ _index));
            }
            var col = Column(12f);
            Header(col, _mode == Mode.Study ? $"STUDY · {TheoryBank.TopicTitle(_topic).ToUpperInvariant()} · {_index + 1} OF {count}" : $"THEORY TEST · QUESTION {_index + 1} OF {count}",
                   q.Text);
            // progress bar
            var bar = UIKit.Panel(col, "Progress", new Color(1f, 1f, 1f, 0.08f));
            UIKit.Size(bar, 6);
            var fill = UIKit.Panel(bar.transform, "Fill", UIKit.Brand);
            UIKit.Anchor(fill.rectTransform, Vector2.zero, new Vector2((_index + 1f) / count, 1f), Vector2.zero, Vector2.zero);
            UIKit.Size(UIKit.Label(col, "", 10, UIKit.TextDim), 8);
            for (int i = 0; i < q.Options.Length; i++)
            {
                int idx = i;
                var b = UIKit.Button(col, $"{i + 1}.  {Shown(i)}", () => Choose(idx), 27);
                var lbl = UIKit.ButtonLabel(b);
                lbl.alignment = TextAnchor.MiddleLeft;
                lbl.fontStyle = FontStyle.Normal;
                UIKit.Size(b, 88);
                _answers.Add(b);
            }
            if (_mode == Mode.Test && _test.Items[_index].Answered) Mark(_test.Items[_index].Chosen);
            _feedback = UIKit.Label(col, "", 23, UIKit.Text, TextAnchor.UpperLeft);
            _feedback.supportRichText = true;
            UIKit.Size(_feedback, 170);
            var row = UIKit.Rect(col, "Buttons");
            UIKit.Size(row, 80);
            UIKit.HStack(row, 16);
            if (_mode == Mode.Test && _index > 0) UIKit.Button(row, "Back", () => { _index--; ShowQuestion(); }, 28);
            _next = UIKit.Button(row, _mode == Mode.Study ? "Check answer" : (_index == count - 1 ? "Finish the test" : "Next question"), OnNext, 28, UIKit.Accent);
            UIKit.Button(row, _mode == Mode.Study ? "Topics" : "Leave the test", () => { if (_mode == Mode.Study) ShowTopics(); else _onClose?.Invoke(); }, 28);
            Select(_answers.Count > 0 ? _answers[0].gameObject : null);
        }

        internal void Choose(int shown)
        {
            if (_revealed) return;
            _chosen = shown;
            if (_mode == Mode.Test) _test.Items[_index].Chosen = shown;
            Mark(shown);
            Select(_next != null ? _next.gameObject : null);
        }

        void Mark(int shown)
        {
            _chosen = shown;
            for (int i = 0; i < _answers.Count; i++) UIKit.Paint(_answers[i], i == shown ? UIKit.AccentDim : UIKit.ButtonColor);
        }

        internal void OnNext()
        {
            if (_mode == Mode.Study)
            {
                if (!_revealed)
                {
                    if (_chosen < 0) { _feedback.text = "<color=#FFC24D>Choose an answer first.</color>"; return; }
                    _revealed = true;
                    var q = CurrentQuestion;
                    int right = CorrectShown;
                    bool ok = _chosen == right;
                    if (ok) _studyRight++;
                    for (int i = 0; i < _answers.Count; i++)
                        UIKit.Paint(_answers[i], i == right ? new Color(0.10f, 0.45f, 0.22f, 1f) : i == _chosen ? new Color(0.55f, 0.10f, 0.10f, 1f) : UIKit.ButtonColor);
                    _feedback.text = (ok ? "<color=#5BE38A><b>Right.</b></color> " : "<color=#FF6B6B><b>Not quite.</b></color> ") + q.Explanation + $"\n<color=#A8AFB8>{q.Source}</color>";
                    UIKit.ButtonLabel(_next).text = _index == _study.Count - 1 ? "Finish the topic" : "Next question";
                    return;
                }
                if (_index < _study.Count - 1) { _index++; ShowQuestion(); return; }
                ShowStudyDone();
                return;
            }
            if (_chosen < 0) { _feedback.text = "<color=#FFC24D>Choose an answer first.</color>"; return; }
            if (_index < _test.Items.Count - 1) { _index++; ShowQuestion(); return; }
            if (_test.AnsweredCount < _test.Items.Count) { _feedback.text = "<color=#FFC24D>Some questions are not answered yet: use Back.</color>"; return; }
            FinishTest();
        }

        void ShowStudyDone()
        {
            Clear();
            var col = Column();
            Header(col, "STUDY", $"{TheoryBank.TopicTitle(_topic)}: {_studyRight} of {_study.Count} right");
            UIKit.Size(UIKit.Label(col, _studyRight == _study.Count ? "All right. Try another topic, or the test." : "Go through the topic again to see the rules you missed.", 26, UIKit.TextDim, TextAnchor.UpperLeft), 80);
            var row = UIKit.Rect(col, "Buttons");
            UIKit.Size(row, 80);
            UIKit.HStack(row, 16);
            var again = UIKit.Button(row, "Again", () => StartStudy(_topic), 28, UIKit.Accent);
            UIKit.Button(row, "Topics", ShowTopics, 28);
            UIKit.Button(row, "Take the theory test", StartTest, 28);
            Select(again.gameObject);
        }

        void FinishTest()
        {
            _mode = Mode.Result;
            int score = _test.Score;
            bool passed = _test.Passed;
            bool licence = SchoolProgress.Record(new SchoolAttempt { stage = SchoolStage.Theory, passed = passed, score = score, summary = $"{score} of {_test.Items.Count} right" });
            var lines = new System.Text.StringBuilder();
            lines.Append($"MASAR theory test ({DateTime.Now:yyyy-MM-dd HH:mm})\nscore={score}/{_test.Items.Count}\npassMark={TheoryBank.PassMark}\npassed={(passed ? "yes" : "no")}\n");
            foreach (var it in _test.Items)
                lines.Append($"{(it.Correct ? "right" : "WRONG")}\t{it.Question.Id}\t{it.Question.Source}\n");
            SchoolProgress.SaveReport(SchoolStage.Theory, lines.ToString());
            Clear();
            var col = Column();
            Header(col, "THEORY TEST RESULT", passed ? "Passed" : "Not passed");
            UIKit.Size(UIKit.Label(col, $"<color={(passed ? "#5BE38A" : "#FF6B6B")}><b>{score} of {_test.Items.Count}</b></color> right. {TheoryBank.PassMark} are needed to pass (MASAR's format: the official test format is not published).", 30, UIKit.Text, TextAnchor.UpperLeft), 90).GetComponent<Text>().supportRichText = true;
            string next = passed ? "Next: the yard test in the school yard, from the driving school menu." : "Study the topics you missed, then try again.";
            if (licence) next = "All three tests passed: your MASAR licence is ready in the driving school menu.";
            UIKit.Size(UIKit.Label(col, next, 26, UIKit.TextDim, TextAnchor.UpperLeft), 70);
            var row = UIKit.Rect(col, "Buttons");
            UIKit.Size(row, 80);
            UIKit.HStack(row, 16);
            var review = UIKit.Button(row, $"Review the answers ({_test.Items.Count - score} wrong)", ShowReview, 28, UIKit.Accent);
            UIKit.Button(row, "Done", () => _onClose?.Invoke(), 28);
            Select(review.gameObject);
        }

        void ShowReview()
        {
            _mode = Mode.Review;
            Clear();
            var col = Column(10f);
            Header(col, "REVIEW", $"{_test.Score} of {_test.Items.Count} right: wrong answers first");
            UIKit.ScrollColumn(col, "Scroll", out var content);
            UIKit.Size(content.parent.parent.GetComponent<RectTransform>(), 860);
            UIKit.VStack(content, 18, new RectOffset(0, 16, 4, 16), true);
            var order = new List<TheoryTest.Item>(_test.Items);
            order.Sort((a, b) => a.Correct.CompareTo(b.Correct));
            foreach (var it in order)
            {
                var q = it.Question;
                string yours = it.Answered ? it.Shown(it.Chosen) : "(no answer)";
                var t = UIKit.Label(content,
                    $"<b>{q.Text}</b>\n" +
                    (it.Correct ? $"<color=#5BE38A>Your answer: {yours}</color>" : $"<color=#FF6B6B>Your answer: {yours}</color>\n<color=#5BE38A>Right answer: {q.Options[0]}</color>") +
                    $"\n{q.Explanation}\n<color=#A8AFB8>{q.Source}</color>", 23, UIKit.Text, TextAnchor.UpperLeft);
                t.supportRichText = true;   // the column sizes it to its text
            }
            var row = UIKit.Rect(col, "Buttons");
            UIKit.Size(row, 80);
            UIKit.HStack(row, 16);
            var done = UIKit.Button(row, "Done", () => _onClose?.Invoke(), 28, UIKit.Accent);
            UIKit.Button(row, "Study by topic", ShowTopics, 28);
            Select(done.gameObject);
        }

        static void Select(GameObject go)
        {
            if (go != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || (_mode != Mode.Study && _mode != Mode.Test)) return;
            for (int i = 0; i < _answers.Count && i < 4; i++)
            {
                var key = i == 0 ? kb.digit1Key : i == 1 ? kb.digit2Key : i == 2 ? kb.digit3Key : kb.digit4Key;
                if (key.wasPressedThisFrame) Choose(i);
            }
        }
    }
}
