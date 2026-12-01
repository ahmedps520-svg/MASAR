# MASAR: the driving school and its tests

**Written 2026-11-30 (Month 5).** This page records what the driving school is based on: which parts come from official sources, and which parts are MASAR's own choices.

Code:
- `Assets/Masar/Code/Game/School/`: the question bank, progress, faults, the yard and road examiners, and the route planner.
- `Assets/Masar/Code/Game/UI/SchoolPanel.cs`, `TheoryPanel.cs` and `ExamHud.cs`: the screens.
- `Assets/Masar/Code/Editor/SchoolYardBuilder.cs`: the training yard.

## Sources

1. **The Saudi Traffic Law** (نظام المرور), Royal Decree M/85 of 26/10/1428H with its amendments, on the Bureau of Experts site:
   https://laws.boe.gov.sa/BoeLaws/Laws/LawDetails/85364e57-c01e-41ba-8def-a9a700f183e9/1
   - Read again on 2026-11-30 for the licence articles (32–49), the rules of the road (50–58), accidents (59–63) and penalties (66–79), and for violations tables 1–8.
   - How fines and amendments are handled is in `TRAFFIC_RULES.md`.
2. **The regulations for driving schools**: لائحة الأحكام المنظمة لإنشاء وتشغيل مدارس لتعليم قيادة المركبات ومزاولة مهنة تعليم القيادة. Published in Umm Al-Qura, the official gazette, on 9/3/1443H (15 October 2021):
   https://www.uqn.gov.sa/details?p=18426
   - **Article 1 (18)** defines the test: after the required theory and practical training hours, the trainee takes a practical test of the skills needed to drive safely, and a theory test of their knowledge of the Traffic Law and its Executive Regulations, the rules of the road, traffic signs and signals, and general safety rules. The traffic authority (or whoever the General Directorate of Traffic delegates) runs the test.
   - **Article 4** gives a committee of the General Directorate of Traffic the job of setting the theory and practical test procedure, the training programmes and the equipment (paragraphs 4, 5 and 8).
   - **Article 12 (13)**: the school gives the trainee a certificate when the training stages are complete.
   - **Article 12 (22)**: the school is responsible for accidents during training, unless the trainee was negligent.

**Not found:**
- the committee's test procedure;
- the Executive Regulations of the Traffic Law (ministerial decision 2249 of 10/3/1441H);
- any official list of yard manoeuvres, bay sizes, numbers of questions or pass marks.

Secondary sites (driving-school blogs, practice-test sites, news) describe yard tests with parking and slope exercises, but they disagree with each other and are not official, so they were not used for any figure.

## What is official and what is MASAR's

| Part | Basis |
|---|---|
| Rules taught and asked in the theory course | The Traffic Law. Every question cites its article or table, and keeps the law's Arabic wording in the data (`TheoryQuestion.LawText`) |
| The theory test covers law, rules of the road, safety | Regulations for driving schools, Article 1 (18) |
| 20 questions, 16 to pass, drawn across 10 topics | **MASAR's format** |
| A practical test of the skills to drive safely, in a yard and on the road | Regulations for driving schools, Article 1 (18) |
| The five yard exercises, the yard's layout, bay 2.7 × 5.5 m, parallel box 7.0 × 2.5 m, 10 % ramp, time limits, allowed corrections | **MASAR's choices** (`YardLayout.cs`) |
| Road-test faults that are offences: speeding, red light, wrong way, no headlights, collisions, hitting a pedestrian, turning from the wrong lane, not keeping within the lane | The Traffic Law (tables 1, 2, 6, 8; Articles 62, 63) |
| Road-test faults that are driving-test practice: no signal, stopping over the stop line, following too closely, slightly over the limit, stalling, not waiting for a pedestrian on a crossing | **MASAR test rules**. The Traffic Law's tables have no item naming them. Not waiting for a pedestrian is marked serious under the law's general principle (Article 50) |
| Serious faults fail; more than 10 minor (road) or 5 minor (yard) fail | **MASAR's marking** |
| Licence card | **MASAR's**. It says on it that it is not a driving licence |

## The theory course

- **The bank:** 70 questions in 10 topics:
  - licences and documents;
  - rules of the road;
  - priority and junctions;
  - lights and visibility;
  - speed limits;
  - lanes and overtaking;
  - safety in the car;
  - pedestrians, school buses and emergencies;
  - accidents;
  - fines and penalties.

  They were written for MASAR from the law's text; no question bank was copied. Wrong answers are written to be plausible, and each is ruled out by the law.
- **What the questions avoid:**
  - amounts the law's site does not settle (the fines of tables 1–4, see `TRAFFIC_RULES.md`);
  - details that live only in the Executive Regulations, which were not read.

  Fines are asked only where the text is clear: Table 8 (speeding), Article 73 (paying within 30 days), Article 71 (late renewal) and Article 62.
- **Study mode:** one topic at a time. After each answer you see the right one, an explanation, the source and the law's own Arabic wording.
- **In Arabic (2026-12-01):** every question, option and explanation was written in Arabic too (`TheoryBankArabic.cs`), from the law's wording, with the options in the same order. Sources read "نظام المرور، المادة 57؛ الجدول 3". Fines are written "من 150 إلى 300 ريال".
- **The test:**
  - 20 questions. Each topic's questions are shuffled, and the questions are taken one topic at a time in turn, so all 10 topics are asked. The answers are shuffled too.
  - No feedback until the end.
  - Then the score and a review: wrong answers first, each with the right answer, the rule and the source.
- **Not in the bank:**
  - **Traffic-sign questions.** They need the official sign drawings (the Ministry's sign manual was not found). The Arabic text on the signs is no longer a problem: the UI has an Arabic font since 2026-12-01.
  - **Signal-colour meanings.** These are in the Executive Regulations, which were not read.

## The yard (M5-3)

A walled compound, generated by `SchoolYardBuilder`:
- a 140 × 100 m asphalt pad;
- the school building;
- palms and lights;
- five exercises, all laid out from `YardLayout.cs`.

| Exercise | Layout | Finished when | Faults |
|---|---|---|---|
| Slalom | 7 loose cones 9 m apart | The car crosses the finish line, having passed the cones on alternating sides (first cone on the right) | Cone touched (minor). Cone passed on the wrong side (not completed) |
| Reversing in a straight line | A lane 3.0 m wide and 30 m long, with posts every 6 m | The whole car is past the far line | Wheel on a line, post touched, more than 2 changes of direction (minor). Leaving the lane (not completed) |
| Reversing into a bay | 6 bays of 2.7 × 5.5 m; the target bay has posts at its back corners | The car is stopped in P, or with the parking brake | Facing out, all corners inside (6 cm grace), within 6°: no fault. Up to 35 cm over or 14° crooked: minor. Worse, or nose-in: not completed |
| Parallel parking | A 7.0 × 2.5 m box against a black-and-yellow kerb | As for the bay | As for the bay. Also more than 35 cm from the kerb (minor), touching the kerb (minor), mounting it (serious) |
| Hill start | A 10 % ramp with parapets, and a stop line on the climb | The car stops with its front within 1.5 m before the line and holds, then moves off and drives down the far side | Rolling back more than 0.3 m (minor) or more than 1 m (serious). Passing the line by more than 1 m without stopping (not completed). Stopping 0.3–1 m over the line (minor) |

All exercises:
- stalling is a minor fault;
- hitting anything else is serious;
- running out of time means not completed.

The test is all five in order, in the school car. Practice is any exercise in any car, with live gaps, angles and kerb distance, and a top-down view (rendered while slower than 15 km/h). It can be restarted from the pause menu.

## The road test (M5-4)

- **Route.** `RoutePlanner` walks the city lane graph from the start: 7 junctions with a choice, at least 1.5 km. At each junction it picks straight on, right or left (and now and then a U-turn) by weighted chance, never onto a road that dead-ends within 400 m.
- **Following.** The car's lane comes from the violation monitor. Lanes of the same road and direction count as the same road. A wrong turn is not a fault: after 2 s off the route, the examiner plans a new route from there.
- **Directions.** "In 80 m, turn left at the lights", from about 90 m (or 7 s) before the stop line.
- **The end.** After the last junction: "Pull up on the right when it is safe". The car must stop for 2 s in the right-hand lane, away from a stop line, after signalling right.
- **Conditions.** Tests are taken by day, in clear weather, in the school car, with at least light traffic. AI cars that must give way at a junction also give way to the player (KNOWN_ISSUES C4), so a crash caused by an AI car turning across the player is not expected; any collision still fails the test.

| Fault | Severity | How it is detected |
|---|---|---|
| Speeding, red light, wrong way, no headlights, collision, hitting a pedestrian | Serious | The Month 4 violation monitor's events |
| Not waiting for a pedestrian on a crossing | Serious | Passing within 6 m of a crossing pedestrian, in the car's path, faster than 9 km/h |
| No signal before a turn | Minor | The indicator in the turn's direction was not on during the 6 s before entering the junction. The wrong indicator counts too |
| No signal for a lane change | Minor | Moving to another lane of the same road without the indicator that way in the last 5 s |
| Turned from the wrong lane | Minor | The approach lane used has no connector for that move (Table 2, junction arrangements) |
| Not keeping within the lane | Minor | More than 1.3 m off the lane's middle for 4 s while moving (once every 20 s at most) |
| Stopped over the stop line | Minor | Stopped at a red light with the front more than 0.5 m past the painted stop line (5.2 m before the junction; AI cars and the autopilot wait 1 m behind it) |
| Following too closely | Minor | Less than 1 s behind a car ahead for 3 s, above 30 km/h (once every 30 s at most) |
| Slightly over the limit | Minor | Over the limit, but within Table 8's unfined margin, for 3 s |
| Stalled | Minor | The engine stops |

## Indicators (M5-1)

The player's car had no indicators before Month 5.

- **Controls:**
  - keyboard: Z (left), X (right), H (hazards);
  - gamepad: D-pad left/right, B for hazards;
  - wheel: the rim's D-pad, through the bridge (verified buttons) or connected directly (`hat/left`, `hat/right`, unverified like the other direct-wheel mappings);
  - touch buttons.
- **Lamps:** each car's own lamp meshes are split by side into amber overlays, at 90 flashes a minute.
- **Sound:** a relay click from the synthesised car sound.
- **HUD:** green arrows.
- **Self-cancel:** the indicator switches off once the wheel has turned more than 90° into the turn and come back under 20°, as a cancelling cam does. Lane changes do not cancel it.
