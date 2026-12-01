using System;
using Masar.Game.School;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Masar.Game.UI
{
    /// <summary>
    /// The driving-school hub (M5-5): the three stages (theory, yard, road) with their status, best
    /// result and attempts, practice and test buttons, the attempt history, and the licence card
    /// once all three are passed. A stage's test opens when the stage before it is passed; practice
    /// is always open.
    /// </summary>
    public sealed class SchoolPanel : MonoBehaviour
    {
        Transform _parent;
        Texture2D _logo;
        Action<SchoolRequest> _launch;
        Action _onClose;
        GameObject _sub;

        public static SchoolPanel Create(Transform parent, Texture2D logo, Action<SchoolRequest> launch, Action onClose)
        {
            var (root, box) = UIKit.Modal(parent, "SchoolPanel", new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f));
            var p = root.gameObject.AddComponent<SchoolPanel>();
            p._parent = parent; p._logo = logo; p._launch = launch; p._onClose = onClose;
            p.Build(box.transform);
            return p;
        }

        void Build(Transform box)
        {
            var d = SchoolProgress.Data;
            var kicker = UIKit.Label(box, Loc.T("MASAR DRIVING SCHOOL"), 24, UIKit.Brand, TextAnchor.LowerLeft, FontStyle.Bold);
            UIKit.Anchor(kicker.rectTransform, new Vector2(0, 1), new Vector2(0.7f, 1), new Vector2(48, -62), new Vector2(0, -28));
            var title = UIKit.Label(box, SchoolProgress.HasLicence ? Loc.T("You hold a MASAR licence") : Loc.T("Theory, yard and road: pass all three"), 42, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(0.8f, 1), new Vector2(48, -126), new Vector2(0, -64));
            var close = UIKit.Button(box, Loc.T("Close"), () => _onClose?.Invoke(), 28);
            UIKit.Place((RectTransform)close.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-40, -30), new Vector2(200, 66));

            // Left: the three stages
            var left = UIKit.Rect(box, "Stages");
            UIKit.Anchor(left, new Vector2(0f, 0f), new Vector2(0.62f, 1f), new Vector2(48, 90), new Vector2(-16, -150));
            UIKit.VStack(left, 16, new RectOffset(0, 0, 0, 0));   // the column sets each child to its Size()
            GameObject first = null;
            first = Stage(left, SchoolStage.Theory, "1", Loc.T("Theory"),
                Loc.F("{0} questions on the Traffic Law, {1} to pass. Study by topic first.", TheoryBank.TestLength, TheoryBank.PassMark),
                d.theoryBest >= 0 ? Loc.F("Best {0} of {1}", d.theoryBest, TheoryBank.TestLength) : "",
                d.theoryAttempts,
                (Loc.T("Study by topic"), () => OpenTheory(false)), (Loc.T("Take the theory test"), () => OpenTheory(true)));
            Stage(left, SchoolStage.Yard, "2", Loc.T("Yard"),
                Loc.T("Slalom, straight reversing, bay parking, parallel parking and a hill start, in the school yard."),
                d.yardBestMinor >= 0 ? Loc.F("Passed with {0} minor faults", d.yardBestMinor) : "",
                d.yardAttempts,
                (Loc.T("Practise an exercise"), OpenExercises), (Loc.T("Take the yard test"), () => Launch(new SchoolRequest { Mode = SchoolMode.YardTest })));
            Stage(left, SchoolStage.Road, "3", Loc.T("Road"),
                Loc.F("A route of 1.5 km or more through Tahlia and Al Rawdah with an examiner, at least {0} junctions, in traffic.", RoadExam.Junctions),
                d.roadBestMinor >= 0 ? Loc.F("Passed with {0} minor faults", d.roadBestMinor) : "",
                d.roadAttempts,
                (Loc.T("Practice route"), () => Launch(new SchoolRequest { Mode = SchoolMode.RoadPractice })), (Loc.T("Take the road test"), () => Launch(new SchoolRequest { Mode = SchoolMode.RoadTest })));

            // Right: licence card or progress, then history
            var right = UIKit.Rect(box, "Side");
            UIKit.Anchor(right, new Vector2(0.62f, 0f), new Vector2(1f, 1f), new Vector2(16, 90), new Vector2(-48, -150));
            UIKit.VStack(right, 14, new RectOffset(0, 0, 0, 0));
            if (SchoolProgress.HasLicence) LicenceCard(right, d);
            else
            {
                int done = (d.theoryPassed ? 1 : 0) + (d.yardPassed ? 1 : 0) + (d.roadPassed ? 1 : 0);
                UIKit.Size(UIKit.Label(right, Loc.T("YOUR LICENCE"), 22, UIKit.Brand, TextAnchor.LowerLeft, FontStyle.Bold), 30);
                UIKit.Size(UIKit.Label(right, Loc.F("{0} of 3 tests passed. The licence also opens the two supercars in the garage.", done), 25, UIKit.Text, TextAnchor.UpperLeft), 80);
            }
            UIKit.Size(UIKit.Label(right, Loc.T("RECENT ATTEMPTS"), 22, UIKit.Brand, TextAnchor.LowerLeft, FontStyle.Bold), 40);
            string hist = "";
            for (int i = d.history.Count - 1, n = 0; i >= 0 && n < 8; i--, n++)
            {
                var a = d.history[i];
                hist += $"<color=#A8AFB8>{a.date}</color>  {SchoolProgress.StageName(a.stage)}: {(a.passed ? "<color=#5BE38A>" + Loc.T("passed") + "</color>" : "<color=#FF6B6B>" + Loc.T("not passed") + "</color>")} · {SchoolProgress.Describe(a)}\n";
            }
            var h = UIKit.Label(right, hist.Length > 0 ? hist.TrimEnd() : Loc.T("No tests taken yet."), 21, UIKit.Text, TextAnchor.UpperLeft);
            h.supportRichText = true;
            UIKit.Size(h, 300);

            var note = UIKit.Label(box,
                Loc.T("The rules come from the Saudi Traffic Law; the test formats, pass marks and yard sizes are MASAR's own, as the official ones are not published. A MASAR licence is not a driving licence. Reports: Files > MASAR > school."),
                18, UIKit.TextDim, TextAnchor.LowerLeft);
            UIKit.Anchor(note.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(48, 20), new Vector2(-48, 80));
            if (first != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first);
        }

        /// <summary>One stage: number, title, status chip, description, best result, two buttons. Returns the first button.</summary>
        GameObject Stage(RectTransform parent, SchoolStage stage, string num, string name, string what, string best, int attempts,
                         (string label, Action action) practice, (string label, Action action) test)
        {
            bool passed = SchoolProgress.Passed(stage), open = SchoolProgress.Unlocked(stage);
            var card = UIKit.Panel(parent, "Stage_" + name, UIKit.PanelLight);
            UIKit.Size(card, 300);
            var bar = UIKit.Panel(card.transform, "Bar", passed ? new Color(0.2f, 0.8f, 0.4f) : open ? UIKit.Brand : new Color(1f, 1f, 1f, 0.15f));
            UIKit.Anchor(bar.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(8f, 0f));
            var n = UIKit.Label(card.transform, num, 72, passed ? new Color(0.35f, 0.85f, 0.5f) : UIKit.TextDim, TextAnchor.UpperCenter, FontStyle.Bold);
            UIKit.Anchor(n.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(18f, 0f), new Vector2(98f, -14f));
            var t = UIKit.Label(card.transform, name, 38, UIKit.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Anchor(t.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(110f, -72f), new Vector2(-24f, -18f));
            string chip = passed ? Loc.T("PASSED") : open ? Loc.T("OPEN") : stage == SchoolStage.Yard ? Loc.T("PASS THE THEORY TEST FIRST") : Loc.T("PASS THE YARD TEST FIRST");
            var c = UIKit.Label(card.transform, chip, 20, passed ? new Color(0.35f, 0.85f, 0.5f) : open ? UIKit.Brand : UIKit.TextDim, TextAnchor.UpperRight, FontStyle.Bold);
            UIKit.Anchor(c.rectTransform, new Vector2(0.4f, 1f), new Vector2(1f, 1f), new Vector2(0f, -60f), new Vector2(-24f, -26f));
            var w = UIKit.Label(card.transform, what + (best.Length > 0 || attempts > 0 ? $"\n<color=#A8AFB8>{best}{(best.Length > 0 && attempts > 0 ? " · " : "")}{(attempts > 0 ? (attempts == 1 ? Loc.F("{0} attempt", attempts) : Loc.F("{0} attempts", attempts)) : "")}</color>" : ""),
                23, UIKit.TextDim, TextAnchor.UpperLeft);
            w.supportRichText = true;
            UIKit.Anchor(w.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(110f, 96f), new Vector2(-24f, -78f));
            var row = UIKit.Rect(card.transform, "Buttons");
            UIKit.Anchor(row, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(110f, 18f), new Vector2(-24f, 88f));
            UIKit.HStack(row, 14);
            var pb = UIKit.Button(row, practice.label, () => practice.action?.Invoke(), 25);
            var tb = UIKit.Button(row, test.label, () => { if (open) test.action?.Invoke(); }, 25, open ? UIKit.Accent : UIKit.ButtonColor);
            tb.interactable = open;
            return pb.gameObject;
        }

        void LicenceCard(RectTransform parent, SchoolProgressData d)
        {
            var card = UIKit.Panel(parent, "Licence", new Color(0.93f, 0.90f, 0.82f, 1f));
            UIKit.Size(card, 360);
            var band = UIKit.Panel(card.transform, "Band", new Color(0.06f, 0.36f, 0.24f, 1f));
            UIKit.Anchor(band.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -70f), Vector2.zero);
            var head = UIKit.Label(band.transform, Loc.T("MASAR TRAINING LICENCE"), 28, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Anchor(head.rectTransform, Vector2.zero, Vector2.one, new Vector2(24f, 0f), new Vector2(-24f, 0f));
            if (_logo != null)
            {
                var img = UIKit.Rect(card.transform, "Logo").gameObject.AddComponent<RawImage>();
                img.texture = _logo;
                img.raycastTarget = false;
                UIKit.Place(img.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -92f), new Vector2(120f, 120f));
            }
            var body = UIKit.Label(card.transform,
                Loc.F("Class: private car\nIssued: {0}\n\nTheory: best {1} of {2}\nYard: {3} minor faults\nRoad: {4} minor faults", d.licenceDate, d.theoryBest, TheoryBank.TestLength, Math.Max(0, d.yardBestMinor), Math.Max(0, d.roadBestMinor)),
                24, UIKit.TextOnLight, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Anchor(body.rectTransform, Vector2.zero, Vector2.one, new Vector2(24f, 50f), new Vector2(-150f, -88f));
            var fine = UIKit.Label(card.transform, Loc.T("Earned in the MASAR simulator. Not a driving licence: real licences are issued by the General Directorate of Traffic."), 17, new Color(0.25f, 0.25f, 0.25f), TextAnchor.LowerLeft);
            UIKit.Anchor(fine.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(24f, 10f), new Vector2(-24f, 52f));
        }

        internal void OpenTheory(bool test)
        {
            if (_sub != null) Destroy(_sub);
            _sub = TheoryPanel.Create(_parent, test, () =>
            {
                if (_sub != null) Destroy(_sub);
                _sub = null;
                Rebuild();
            }).gameObject;
        }

        void OpenExercises()
        {
            if (_sub != null) Destroy(_sub);
            var (root, box) = UIKit.Modal(_parent, "Exercises", new Vector2(0.3f, 0.12f), new Vector2(0.7f, 0.88f));
            _sub = root.gameObject;
            var col = UIKit.Rect(box.transform, "Column");
            UIKit.Anchor(col, Vector2.zero, Vector2.one, new Vector2(40, 30), new Vector2(-40, -30));
            UIKit.VStack(col, 14, new RectOffset(0, 0, 0, 0));
            UIKit.Size(UIKit.Label(col, Loc.T("Practise an exercise"), 38, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold), 60);
            UIKit.Size(UIKit.Label(col, Loc.T("In practice, the gaps and angles are shown as you drive, and you can restart from the pause menu. Use your own car."), 22, UIKit.TextDim, TextAnchor.UpperLeft), 64);
            GameObject first = null;
            for (int i = 0; i < YardLayout.ExerciseCount; i++)
            {
                var ex = (YardExercise)i;
                var b = UIKit.Button(col, $"{i + 1}.  {YardLayout.Title(ex)}", () => Launch(new SchoolRequest { Mode = SchoolMode.YardPractice, Exercise = ex }), 28);
                UIKit.Size(b, 80);
                if (first == null) first = b.gameObject;
            }
            UIKit.Size(UIKit.Button(col, Loc.T("Back"), () => { Destroy(_sub); _sub = null; }, 28), 72);
            if (first != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first);
        }

        void Launch(SchoolRequest r)
        {
            if (_sub != null) Destroy(_sub);
            _launch?.Invoke(r);
        }

        /// <summary>Redraws after progress changed (a theory test taken in the menu).</summary>
        void Rebuild()
        {
            var box = transform.Find("Box");
            if (box == null) return;
            foreach (Transform c in box) Destroy(c.gameObject);
            Build(box);
        }

        void OnDestroy() { if (_sub != null) Destroy(_sub); }
    }
}
