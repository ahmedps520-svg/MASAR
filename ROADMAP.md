# MASAR: Roadmap

This is a six-month plan run as **milestone gates**. Each gate needs passed acceptance criteria and the owner's approval before the next phase starts. Stability beats feature count. Anything that can't be finished is documented and staged, never faked.

Legend: ✅ done · 🟡 in progress · ⬜ not started · ⛔ blocked

## Phase 0 / Month 1: Technical foundation

| Deliverable | Status | Acceptance criteria |
|---|---|---|
| Environment inventory | ✅ | `docs/research/ENVIRONMENT_INVENTORY.md` |
| Engine research and selection | ✅ | Sourced comparison. Unity 6.3 LTS URP selected (PHASE0_RESEARCH §3) |
| Technical architecture | ✅ (draft) | TECHNICAL_ARCHITECTURE.md, including the risk register |
| Repository and docs | ✅ | Public GitHub repo, all seven documents |
| Windows → TestFlight pipeline | 🟡 | Probe compiles on a cloud Mac ✅. iOS Xcode export ✅. Signed TestFlight upload ⛔ needs the Apple secrets (owner) |
| G923 iPadOS investigation | 🟡 | Research ✅. **On-device probe run** ⛔ pending (needs TestFlight) |
| Playable skeleton (menu, car, cameras, input, overlay) | ✅ | Compiles clean, runs in editor + Windows player, UI verified at iPad aspect |
| Vehicle physics foundation | ✅ | Pure-C# model, 6/6 EditMode + 1/1 PlayMode tests |
| Visual benchmark block | ✅ | Generated Jeddah-style block, reviewed and fixed over several render passes |
| Graphics tiers + LOD/occlusion | ✅ | Four tiers measured (PC). Building LOD + baked occlusion |
| **Runs on the iPad** | ⛔ | TestFlight build launches on the iPad Pro M5; overlay numbers recorded in PERFORMANCE_REPORT.md |
| Performance profiling | 🟡 | Overlay + CSV + smoke-test reports working. Device numbers pending |

**Gate 0 exit criteria:** the skeleton runs on the iPad from TestFlight, at least 30 fps sustained on High in the test block for 10 minutes with no thermal `critical` state; G923-on-iPad result recorded; owner approves Month 2 scope.

## Month 2: Vehicles, rendering, and the first real city (approved 2026-11-21)

**Owner approval 2026-11-21.** The owner approved Month 2 and pulled the first real map, AI traffic and pedestrians forward from Months 3–4, with a heavier graphics tier. (On the iPad, Ultra ran at about 90 fps in the test block.) Owner choices:
- Map: Tahlia / Al Rawdah, from OpenStreetMap.
- OSM download: approved.
- Pedestrians: the owner provides Mixamo characters; placeholders until then.

| Deliverable | Status | Acceptance criteria |
|---|---|---|
| Wheel bridge v1 (G923 → PC → Wi-Fi → iPad, FFB) | ✅ | Owner confirmed it works with minimal delay (2026-11-21). A wheel without the PC is to be revisited later |
| First real map: Tahlia / Al Rawdah from OSM (`tools/osm`, `OsmCityBuilder`) | 🟡 | Real road network at real scale (lanes, kerbs, sidewalks, markings, signals). Surveyed + generated buildings. Drivable on the iPad |
| AI traffic v1 (lane graph, IDM, signals, junction conflicts) | 🟡 | Cars follow lanes, stop at red, yield at junctions, react to the player. Lane changes are v2 |
| Pedestrians v1 | 🟡 | Walk the sidewalks with placeholder bodies. Mixamo characters once provided. Road crossing is v2 |
| Max graphics tier | 🟡 | Measured on the iPad in the city |
| City streaming (2026-11-23) | 🟡 | Each 512 m block's buildings is its own scene, loaded around the camera (far boxes stay up until the detail is in). The loading screen waits for the blocks around the car. Done on PC; to be measured on the iPad (memory, hitches while driving) |
| Main menu, intro and logo (2026-11-23) | ✅ | The owner's logo is the app icon, the iPad launch screen and the intro. Menu over a 3D showroom of the selected car. All screens checked at iPad aspect |
| Items below (hero vehicle, physics, audio, APV lighting, Arabic) | ⬜ | As listed |

Dependencies: Gate 0.
- Hero test vehicle in Blender: exterior LOD0–3, cockpit-grade interior, working gauges. A generic design.
- Physics: proper static friction, tire temperature not needed yet, suspension geometry (camber/caster), tuning against reference data, PhysX-collision feel.
- Audio foundation: engine RPM/load blend, interior/exterior mix, tires, wind.
- Rendering: APV lighting scenarios (day/sunset/night), headlights at night, graphics settings validated on the device (each tier measured).
- **Wheel bridge v1** (Windows → iPad over UDP, real FFB driven on the PC). DriverKit spike (go/no-go).
- Arabic text shaping + RTL prototype.
- Acceptance: three distinct vehicle feels from three definitions alone; 60 fps target on High, or a documented reason why not.

## Month 3: Driving feel, a living city, and device numbers (planned 2026-11-26)

The original Month 3 (OSM road tool, road meshes, first real neighbourhood, cell streaming) was pulled into Month 2 and is built: the Tahlia / Al Rawdah map streams in 512 m blocks with AI traffic and pedestrians. Month 3 now takes the Month 2 items still open, plus the parts of Months 3–4 that make the city feel alive. The plan was written and started on 2026-11-26 at the owner's request ("plan month 3 fully and build on it").

| # | Deliverable | Status | Acceptance criteria |
|---|---|---|---|
| M3-1 | **Lane autopilot and benchmark drive.** The car steers itself along the lane graph, keeps to the speed limit (80 km/h at most), stops for red lights and for cars ahead. Used by the smoke test, and by a **Benchmark drive** button on the iPad that records frame times, frames over 50 ms, memory and thermal state and saves a report | 🟡 PC ✅ (177 s, 1.86 km, 0 collisions, 1 frame over 50 ms); iPad run pending | On the PC: a 3-minute drive through Tahlia without leaving the road or hitting anything; the report counts frames over 50 ms. On the iPad: the owner taps the button once and the numbers go into PERFORMANCE_REPORT.md (Gate 0 and the Month 3 streaming criterion) |
| M3-2 | **Audio foundation.** The engine is synthesised from the simulation (firing frequency from rpm and cylinder count, load from throttle and torque), plus turbo whine, tyre squeal from slip, rolling noise and wind (gear-change and indicator clicks: not built). Inside cameras hear a muffled mix. Volume setting. No downloaded sound files | 🟡 Built; tests ✅ (pitch exact at fixed rpm), recorded drive 7 of 12 moments within 5 % (misses under hard acceleration); owner to listen | A recorded smoke-test drive: the engine's main frequency follows rpm × cylinders / 120 within 5 %, squeal only while the tyres slide. Owner listens on the iPad |
| M3-3 | **Time of day: day, sunset, night.** Sun angle, colour and sky exposure per setting. At night: street lamps light the road near the car, the player's headlights (low and high beam), traffic head- and tail-lights, lit windows | 🟡 Built, without lit windows (needs a city rebuild); PC 60 fps on High in all three; shots in `build/screenshots/m3` | Review shots of the same spots in all three; PC frame cost measured; Night playable on High |
| M3-4 | **Physics fixes T3 and T8.** Real static friction when stopped (no creeping on slopes while braking), idle holds 750 rpm | ✅ 0.00 cm on a 10 % slope; idle 750 rpm | New EditMode tests: a braked car on a 10 % slope moves < 1 cm in 10 s; idle settles within ±25 rpm |
| M3-5 | **AI traffic lane changes (MOBIL) with indicators.** Cars move to a faster or freer lane when it is safe, and leave a lane blocked by a stopped car; the indicator blinks before the move | 🟡 2–6 lane changes per PC run; the AI–AI overlaps were found and fixed in Month 4 (M4-3); no indicator review shot yet | Counted lane changes in a PC run, no AI-AI collisions, review shot of a car changing lanes with its indicator on |
| M3-6 | **TestFlight build and docs** | ✅ TestFlight build 32 (2026-11-26) | Shipped, ROADMAP / PROJECT_STATUS / KNOWN_ISSUES / PERFORMANCE_REPORT updated |
| M3-7 | **City fixes from the owner's drive (2026-11-26).** Medians of divided roads were flat asphalt with no kerb and no lanes ("open spaces like an 8 lane road"), and pedestrians walked through buildings that stood on the sidewalk | ✅ PC; TestFlight build 34 (2026-11-26) | Medians raised, kerbed and planted, opening only where a turning path crosses; every junction connector on asphalt (0 of 227,172 m off it); walking positions inside a building 2.7 % → 0.1 % (KNOWN_ISSUES C14, C15). Benchmark drive: 0 collisions, 0 frames over 50 ms |

Not in Month 3, and why:
- **Arabic text and right-to-left UI.** Needs a font that has Arabic (for example Noto Sans Arabic, SIL Open Font License). That is a download, so it waits for the owner's OK.
- **Hero vehicle with a cockpit interior.** Needs modelling in Blender. Not possible without an artist's time or a licensed model.
- **Mesh merging and HLOD.** Wait for the device numbers from M3-1, so the work goes where the iPad actually needs it.
- **Roundabouts, weather, more vehicle types, sourced traffic rules.** Stay in Month 4.

## Month 4: Simulation (planned 2026-11-29)

Started at the owner's request ("just keep building on the game"), right after Month 3. The lane graph, IDM + MOBIL, signals and U-turns are already built (Months 2–3). Month 4 adds weather, the rules and violation detection the driving school needs (Month 5), and a more varied city.

| # | Deliverable | Status | Acceptance criteria |
|---|---|---|---|
| M4-1 | **Weather: Clear, Haze, Dust, Rain** (Settings > World, works with every time of day). Rain: drops around the camera, wet roads (darker and glossy), less tyre grip, rain sound. Haze and dust: thicker tinted air, a dimmer sun. AI cars drive slower and keep longer gaps in rain and dust | 🟡 PC ✅: all four at 59.8–59.9 fps on High with 0 frames over 50 ms; rain costs about 0.2 ms a frame uncapped; wet braking 59.4 m vs 39.0 m dry (test). Review on the iPad | Review shots of the same spots in all four; braking from 100 km/h measurably longer on a wet road (EditMode test); PC frame cost of rain on High |
| M4-2 | **Traffic rules from official sources, and violation detection.** Speeding, running a red light, driving the wrong way, hitting a car or a pedestrian. Shown on screen while driving and kept as a drive log. The base for the Month 5 driving school | ✅ PC: `TRAFFIC_RULES.md` (Traffic Law, laws.boe.gov.sa); 16 detector tests; violation test 7 of 7 reported exactly once; the autopilot drives 3 min with 0 violations. Fines of tables 1–4 to recheck before release | `docs/research/TRAFFIC_RULES.md` with a source for every rule and figure; EditMode tests for each detector; a PC run where each violation happens once and is reported once |
| M4-3 | **More kinds of vehicle and driver.** AI traffic gets SUVs, pickups and vans next to the sedan (self-made, unbranded), and calm, normal and hurried drivers (speed, gaps, how soon they change lanes) | ✅ PC: 20 AI vehicle prefabs (sedan, SUV, pickup, minibus; `build/review/ai_vehicles.png`), three driver profiles. The new overlap log found the M3-5 cause: 3 overlaps in one run, from two connectors merging into one exit lane and from committing at the stop line with a crossing path in use. Fixed: 0 in the next 3-minute run | Review shot of the mix; the AI–AI overlap from M3-5 found and fixed (0 in four PC runs) |
| M4-4 | **Pedestrians cross the road** at signalized junctions while the cars facing them have red, and AI cars wait for anyone on the crossing | ✅ PC: 107 crossings at 64 signalized junctions; watching one junction for 2 min: 79 crossings started, 66 finished, 0 AI cars over a pedestrian | PC run: crossings counted, no AI car drives through a pedestrian |
| M4-5 | **TestFlight build and docs** | ✅ TestFlight build 36 (2026-11-30) | Shipped, docs updated |

Still later: a moving clock (time of day is a fixed setting), lit windows (needs a city rebuild with an emissive window material), roundabout yielding, sourced signal positions.

## Month 5: Driving school (planned 2026-11-30)

Started at the owner's request ("start month five. make sure it's very detailed and not slop"). It builds on the Month 4 rules and violation events. The original Month 5 list also had vehicle selection and free roam: both exist since Month 2.

Sources (`docs/research/DRIVING_TEST.md`):
- **The Traffic Law** (laws.boe.gov.sa) for every rule taught, asked and scored.
- **The 2021 regulations for driving schools** (Umm Al-Qura) for what the licence test covers: a practical test of the skills needed to drive safely, and a theory test on the Traffic Law and its regulations, road rules, signs and signals, and general safety rules.

The official test format is not published. A committee of the General Directorate of Traffic sets it: the number of questions, pass marks, manoeuvres and bay sizes. So MASAR's formats are its own, and the game and the docs say so.

| # | Deliverable | Status | Acceptance criteria |
|---|---|---|---|
| M5-1 | **Turn indicators and hazard lights on the player's car.**<br>Controls: keyboard Z / X / H; gamepad D-pad left/right and B; wheel D-pad (bridge and direct); touch buttons.<br>On every car: amber lamps at the front and rear corners, a relay click, arrows on the HUD. The indicator cancels itself when the wheel comes back after a turn, as in a real car. | 🟡 PC ✅: self-cancel test; the autopilot signals every turn of the road-test route (0 unsignalled turns). Review shot of lit lamps and a try on the G923 D-pad to do | EditMode tests for the self-cancel. Review shot of the lamps lit on the test sedan and an imported car |
| M5-2 | **Theory course and test.**<br>A question bank written for MASAR from the Traffic Law: no copied question banks, and every question names its article or table.<br>Study mode by topic, with the right answer, an explanation and the source after each question.<br>Theory test: 20 random questions, 16 to pass (MASAR's format). After the test, a review of every wrong answer with its source. | ✅ PC: 70 questions in 10 topics, each citing its article or table; 4 EditMode tests; UI shots of the hub, a test question and a study answer | EditMode tests: every question has 3–4 distinct options, exactly one correct answer, a source and a unique id; the test draws 20 distinct questions; scoring and the pass mark. UI shots of a question, the result and the review |
| M5-3 | **Training yard** (a new generated map) **with five manoeuvres:** slalom, reversing in a straight line, reversing into a bay, parallel parking, hill start.<br>Practice: one exercise at a time, with live guidance (gaps, angle, distance to the kerb) and a top-down parking view.<br>Yard test: all five, scored by the examiner. Faults: touching a cone or pole, a wheel on a line, mounting the kerb, too many corrections, rolling back on the hill, stalling, not finishing inside the box. | ✅ PC: yard QA 12/12 (bay straight, crooked, outside, nose-in; parallel near and far; cone; reversing lane straight and on a line; hill starts with the foot brake and the parking brake, 0.00 m rollback in D; brake off in neutral: 0.46 m marked). Yard at 60 fps on High | QA run with the car placed in known positions: inside, crooked and outside a bay, a wheel on a line, a cone hit, each judged as expected. Hill start with the real physics: rollback measured on the 10 % ramp. Yard at 60 fps on PC |
| M5-4 | **Road test in Tahlia.**<br>An examiner gives turn-by-turn instructions on a generated route of 1.5 km or more, with at least 7 junctions where there is a choice. A wrong turn makes the examiner reroute; it is not a fault.<br>Serious faults (the test is failed): the Month 4 violations (speeding, red light, wrong way, headlights, any collision), and not waiting for a pedestrian on a crossing.<br>Minor faults (more than 10 fails): no signal before a turn or lane change, a turn from the wrong lane, not keeping within the lane, stopping over the stop line, following too closely, stalling.<br>Practice mode shows the route on the road and explains each fault as it happens. | ✅ PC: the autopilot drove the test route (9 junctions) with 0 faults and passed; speeding through red lights: 4–5 serious faults, not passed. It also found two older traffic bugs, fixed: cars waited past the painted stop line, and AI cars that must give way did not see the player | PC QA run: the lane autopilot drives a test route and uses the indicators. The route is completed with 0 serious faults, and every fault is logged with time and place. A second run with the autopilot speeding and ignoring red lights: those faults are scored serious and the test fails |
| M5-5 | **Driving-school hub, progress and licence.**<br>DRIVING SCHOOL in the main menu: theory → yard → road, each with its status, best result and attempts. The history is saved (Files > MASAR > school).<br>A licence card once all three are passed (a MASAR training licence, not a real one).<br>The licence unlocks the two supercars in the garage; a Settings switch unlocks every car for testing. | 🟡 PC: hub, theory, yard and road screens captured at iPad aspect; garage lock and Settings switch built. Licence card and a full pass of all three by hand not yet shot | UI shots of every screen; progress survives a restart; the car lock follows the licence and the switch |
| M5-6 | **TestFlight build and docs** | ✅ TestFlight build 38 (2026-12-01) | Shipped, docs updated |

Not in Month 5, and why:
- **Arabic UI.** It needed a font with Arabic, a download that waited for the owner's OK. Built right after Month 5 (next section).
- **Traffic-sign questions.** They need the official sign drawings. Saudi signs also carry Arabic text, which the UI font cannot draw.
- **Extra areas.** Another OpenStreetMap download needs the owner's OK.
- **Vehicle settings (assists, tuning).** Moved to Month 6.

## Arabic UI (2026-12-01)

The owner approved the Arabic font download on 2026-12-01 ("Yes, download it"), and the Arabic UI was built the same day.

| # | Deliverable | Status | Acceptance criteria |
|---|---|---|---|
| AR-1 | **Arabic font.** Noto Sans Arabic (SIL OFL 1.1) from the official Noto release, with its line metrics set for UI rows (1.5 em instead of 2.11 em). Latin letters and brackets fall back to the built-in font | ✅ PC | ASSET_INVENTORY row with source, hashes and licence; licence text in the app (About); a test that the font has every glyph the Arabic text needs |
| AR-2 | **Arabic shaping and right-to-left text in the existing UI.** Letters in their joined forms, lam-alef ligatures, the Unicode bidirectional order (numbers and Latin words inside Arabic keep their order, brackets mirror, rich text stays nested), line wrapping in reading order | ✅ PC: 14 EditMode tests (59 in all pass); layout 5 µs per HUD line, 41 µs for a 209-character paragraph (shaping and order, before the engine measures the text) | Tests for joining forms, ligatures, marks, display order, mirroring, tags and wrapping; review screenshots of every screen |
| AR-3 | **Language setting and Arabic UI text.** Settings > Language (English / العربية); until it is set, the device language. Every text the player reads, in Modern Standard Arabic with Saudi road terms: 483 strings. Menus and dialogs mirror (rows from the right); the HUD and touch controls keep their places | ✅ PC: 483 texts; Arabic screenshot run of every screen, 0 left in English; yard 60 fps with the Arabic HUD | An EditMode test: every text in the code has Arabic with the same values, and nothing in the table is unused; the screenshot run in Arabic lists no text left in English |
| AR-4 | **Theory course in Arabic.** All 70 questions, their options and explanations, and the sources ("نظام المرور، المادة 57"). The law's own Arabic wording is now shown under each explanation, in both languages | ✅ PC | A test: every question has Arabic, with the same options in the same order |
| AR-5 | **TestFlight build and docs** | ✅ TestFlight build 40 (2026-12-01) | Shipped, docs updated |

Limits (KNOWN_ISSUES A1–A7): no mark positioning (the UI text has no harakat), the HUD is not mirrored, the performance overlay and logs stay in English, the language is changed from the main menu.

## Month 6: Polish and TestFlight

- Optimization, thermal soak tests, memory tests, UI polish, wheel calibration UX, bug fixing, external TestFlight build.

## Dependency notes

- The **city scale** depends on the **memory/thermal budget measured on the device**. Gate 0 must produce real numbers first.
- **G923 support on the iPad** depends on the probe result plus the bridge or DriverKit spikes. No gameplay system may require the wheel.
- **Traffic rules and the driving exam** depend on sourced legal research, scheduled in Month 4/5.
