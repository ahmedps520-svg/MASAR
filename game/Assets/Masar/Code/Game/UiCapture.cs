using System.Collections;
using System.IO;
using Masar.Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Masar.Game
{
    /// <summary>
    /// QA only, enabled by the "-masarUiCapture" launch argument: steps through every screen
    /// (intro, main menu, garage, settings, devices, about, drive HUD with touch controls, pause,
    /// in-game settings), saves a screenshot of each to persistentDataPath/ui_*.png, then quits.
    /// It checks the UI layout at the iPad aspect ratio without needing a touchscreen.
    /// </summary>
    public sealed class UiCapture : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void MaybeStart()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-masarUiCapture") < 0) return;
            var go = new GameObject("MASAR UiCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<UiCapture>();
        }

        private string _dir;

        private IEnumerator Shot(string name, float settle = 0.6f)
        {
            yield return new WaitForSecondsRealtime(settle);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_dir, $"ui_{name}{(Loc.Arabic ? "_ar" : "")}.png");
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log($"[MASAR ui] {path}");
            yield return new WaitForSecondsRealtime(0.4f);
        }

        private IEnumerator Start()
        {
            _dir = Application.persistentDataPath;
            if (SceneManager.GetActiveScene().name != "MainMenu") { SceneManager.LoadScene("MainMenu"); yield return null; }
            // The intro, caught while the logo and wordmark are fully in
            yield return Shot("00_intro", 2.6f);
            while (IntroSequence.Playing) yield return null;
            var menu = FindFirstObjectByType<MainMenu>();
            yield return Shot("01_main_menu", 1.2f);
            if (menu != null)
            {
                menu.ToggleCars(); yield return Shot("02_garage");
                menu.ToggleCars();
                menu.ToggleSettings(); yield return Shot("03_settings");
                menu.ToggleSettings();
                menu.ToggleDevices(); yield return Shot("04_devices");
                menu.ToggleDevices();
                menu.ToggleAbout(); yield return Shot("05_about");
                menu.ToggleAbout();
                // Driving school (M5-5): the hub, a theory question, a study answer with its source
                menu.ToggleSchool(); yield return Shot("11_school");
                var school = FindFirstObjectByType<SchoolPanel>();
                if (school != null)
                {
                    school.OpenTheory(true); yield return Shot("12_theory_test");
                    var tp = FindFirstObjectByType<TheoryPanel>();
                    if (tp != null)
                    {
                        tp.StartStudy(Masar.Game.School.TheoryTopic.Priority);
                        tp.Choose(1); tp.OnNext(); yield return Shot("13_theory_study_answer");
                        Destroy(tp.gameObject);
                    }
                }
                menu.ToggleSchool();
            }

            // The training yard: a practice briefing, then the exercise with the touch controls and the top view
            if (Application.CanStreamedLevelBeLoaded(Masar.Game.School.YardLayout.SceneName))
            {
                Masar.Game.School.SchoolSession.Pending = new Masar.Game.School.SchoolRequest { Mode = Masar.Game.School.SchoolMode.YardPractice, Exercise = Masar.Game.School.YardExercise.Bay };
                SceneManager.LoadScene(Masar.Game.School.YardLayout.SceneName);
                yield return new WaitForSecondsRealtime(2.5f);
                yield return Shot("14_yard_briefing");
                var yard = FindFirstObjectByType<Masar.Game.School.YardExam>();
                var ys = FindFirstObjectByType<DriveSession>();
                if (yard != null && ys != null)
                {
                    yard.StartRun();
                    ys.ForceTouchControls(true);
                    yield return Shot("15_yard_bay_touch", 1.5f);
                }
            }

            SceneManager.LoadScene("TestBlock");
            yield return new WaitForSecondsRealtime(2.0f);
            var session = FindFirstObjectByType<DriveSession>();
            if (session != null)
            {
                session.ForceTouchControls(true);
                yield return Shot("06_drive_touch");
                session.SetPaused(true); yield return Shot("07_pause");
                session.OpenSettings(); yield return Shot("08_pause_settings");
                session.SetPaused(false);
            }

            // The city through the menu: the loading screen while the building blocks stream in, then the street
            if (Application.CanStreamedLevelBeLoaded("Tahlia"))
            {
                SceneManager.LoadScene("MainMenu");
                yield return null; yield return null;
                menu = FindFirstObjectByType<MainMenu>();
                if (menu != null)
                {
                    menu.OnDrive("Tahlia");
                    while (SceneManager.GetActiveScene().name != "Tahlia") yield return null;
                    yield return Shot("09_loading_city", 0.05f);
                    float t0 = Time.realtimeSinceStartup;
                    while (!Masar.World.CityLodManager.Settled && Time.realtimeSinceStartup - t0 < 120f) yield return null;
                    yield return Shot("10_city_start", 1.2f);
                }
                // The road test: briefing, then the examiner's panel and directions
                SceneManager.LoadScene("MainMenu");
                yield return null; yield return null;
                menu = FindFirstObjectByType<MainMenu>();
                if (menu != null)
                {
                    menu.LaunchSchool(new Masar.Game.School.SchoolRequest { Mode = Masar.Game.School.SchoolMode.RoadTest, Seed = 7 });
                    while (SceneManager.GetActiveScene().name != "Tahlia") yield return null;
                    float t1 = Time.realtimeSinceStartup;
                    while (!Masar.World.CityLodManager.Settled && Time.realtimeSinceStartup - t1 < 120f) yield return null;
                    yield return Shot("16_road_briefing", 1.5f);
                    var road = FindFirstObjectByType<Masar.Game.School.RoadExam>();
                    if (road != null) { road.StartRun(); yield return Shot("17_road_test", 3f); }
                }
            }
            // Texts still shown in English in the Arabic UI (Loc.T found no entry): the list should be empty
            if (Loc.Arabic) File.WriteAllLines(Path.Combine(_dir, "ui_missing_ar.txt"), Loc.Missing);
            Application.Quit(0);
        }
    }
}
