# MASAR: Saudi traffic rules used by the game

**Read 2026-11-29 (M4-2).** Every rule and figure the game uses is listed here with its source. Code: `Assets/Masar/Code/Game/Rules/TrafficRules.cs` (data and detectors) and `ViolationMonitor.cs` (detection while driving).

## Source

**The Saudi Traffic Law** (نظام المرور), Royal Decree No. M/85 of 26/10/1428H, published by the Bureau of Experts at the Council of Ministers:
https://laws.boe.gov.sa/BoeLaws/Laws/LawDetails/85364e57-c01e-41ba-8def-a9a700f183e9/1

The amendments that matter here:
- **Royal Decree M/70 of 6/11/1437H** added violations tables 5, 6 and 7, with paragraphs 5–7 of Article 68.
- **Royal Decree M/115 of 5/12/1439H** added Table 8 (speeding, as text) and amended Articles 61, 62, 63 and 68 again. Those article changes are attached only as a scan of the decree (41 pages, no text layer) and were not read.

How to read the page: each article shows the **original 1428H text**. Its amendments sit in an "تعديلات المادة" popup: M/70 as text, M/115 only as that scan. So:
- the fines for tables 1–4 below are the original text's;
- tables 5–7 are as amended by M/70;
- Table 8 is as added by M/115.

M/115 may have changed the table 1–4 amounts. Recheck them before release.

Not used, and why:
- **The Executive Regulations** (اللائحة التنفيذية) were not found on laws.boe.gov.sa. They hold details such as what each signal colour means and where pedestrians may cross.
- **The Ministry of Interior's online list of violations** did not load outside a signed-in portal page.

The Ministry may publish newer fine amounts than the law's text. Before any public release, recheck the figures against the Ministry (Moroor / Absher). Secondary sites (news, blogs) were not used.

## Fines by violations table (Article 68, as amended)

| Table | Fine (SAR) | Other penalty | Paragraph of Article 68 |
|---|---|---|---|
| 1 | 500–900 | or impounding with the fine | (1), original text |
| 2 | 300–500 | or impounding with the fine | (2), original text |
| 3 | 150–300 | | (3), original text |
| 4 | 100–150 | | (4), original text |
| 5 | 1,000–2,000 | | (5), added by M/70 |
| 6 | 3,000–6,000 | impounding until the violation is removed | (6), added by M/70 |
| 7 | 5,000–10,000 | impounding until the violation is removed | (7), added by M/70 |

Article 73 covers payment. A driver who pays within 30 days pays the minimum. After that, the maximum is due.

## What the game detects

| Violation | The law's wording | Where | Fine used | How the game decides |
|---|---|---|---|---|
| Speeding | تجاوز السرعة المحددة | Table 8 (M/115). The older tables 1 and 2 also list speeding by more than 25 km/h and by up to 25 km/h; Table 8 is the newer, tiered schedule | By excess, see below | More than 10 km/h over the limit of the lane the car is in (more than 5 km/h on 140 km/h roads) for 2 s. One report per episode; it ends after 3 s back within the tolerance. The log keeps the episode's worst excess |
| Running a red light | تجاوز إشارة المرور الضوئية أثناء الضوء الأحمر | Table 6 (also in Table 1 of the original law) | 3,000–6,000 | The car's centre enters the junction (the end of its approach lane, 5.2 m past the painted stop line) while that approach is red. Amber is not fined. Stopping with the front over the painted line is a minor driving-test fault, not this offence (DRIVING_TEST.md) |
| Driving against the traffic | قيادة المركبة بالاتجاه المعاكس لحركة السير | Table 1 | 500–900 | Every lane within 2.2 m of the car runs against its direction of travel, outside junctions, for 2 s at over 7 km/h |
| No headlights in poor visibility or a tunnel | عدم استخدام الأنوار اللازمة عند السير أو في الأحوال الجوية التي تكون فيها الرؤية غير واضحة; قيادة المركبة داخل الأنفاق بدون إضاءة أنوارها | Table 1 | 500–900 | Headlights off for 5 s while moving: at night, in dust or rain, or in a tunnel (below ground with a roof overhead) |
| Traffic accident | حادث مروري (Article 2, item 40). A minor accident damages property only. A serious one causes death, injury or loss | Article 2 (40); Article 63 | No fixed fine. Article 63: a driver in an accident must stop, report it and help the injured. The original text set a penalty for not doing so of up to SAR 2,000 and/or 3 months; M/70 raised the fine to up to SAR 10,000. M/115 amended the article again (not read) | Impact with another vehicle above 1 m/s, or with a building or roadside object above 2 m/s. The same object counts once per 4 s |
| Hitting a pedestrian | حادث مروري جسيم (serious accident) | Article 62: injuring or killing a person in a traffic accident through transgression or negligence | Up to 10,000, and/or up to 1 year in prison (the court decides); text as shown before M/115 | Any impact with a pedestrian above 0.5 m/s |

### Speeding fines (Table 8)

| Road limit | Over the limit by | Fine (SAR) |
|---|---|---|
| 120 km/h or less | more than 10, up to 20 km/h | 150–300 |
| | more than 20, up to 30 km/h | 300–500 |
| | more than 30, up to 40 km/h | 800–1,000 |
| | more than 40, up to 50 km/h | 1,200–1,500 |
| | more than 50 km/h | 1,500–2,000 |
| 140 km/h | more than 5, up to 10 km/h | 300–500 |
| | more than 10, up to 20 km/h | 800–1,000 |
| | more than 20, up to 30 km/h | 1,200–1,500 |
| | more than 30 km/h | 1,500–2,000 |

## Speed limits on the map

The law does not set urban limits itself. Limits are posted per road. The map uses:
- the OSM `maxspeed` tag where a road has one;
- otherwise, a default per road class. These are MASAR's values, not official ones: trunk 90, primary 70, secondary 60, tertiary 50, links 40, service 20, residential and others 40 km/h.

The current limit is shown in a sign next to the speedometer (KNOWN_ISSUES C16).

## Other rules in the law, not detected yet

Not detected yet (Month 5 candidates):
- **Not stopping fully at a stop sign** (Table 1). There are no stop signs on the map.
- **Not giving way:**
  - at a give-way sign (Table 1);
  - to the right at junctions of equal priority (Table 1);
  - to the main road (Table 1);
  - to cars already in a roundabout (Table 1).
- **Lane discipline:**
  - not keeping within lane markings (Table 2);
  - driving in lanes not meant for it (Table 3).
- **Seat belt** (Table 3). It is not modelled.
- **Hand-held phone use** (Table 3). It is not modelled.
- **Stunt driving (التفحيط, Article 69, as amended by M/70):** a fine of SAR 20,000 the first time, plus 15 days' impounding and referral to court.
- **Pedestrian rules:**
  - Article 55: pedestrians must walk in the places made for them.
  - Table 4 fines pedestrians who cross outside those places.

  No table item found in the law names a driver's failure to give way to pedestrians at a crossing. That detail would be in the Executive Regulations.
