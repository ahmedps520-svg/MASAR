using System;
using System.Collections.Generic;

namespace Masar.Game.School
{
    public enum TheoryTopic { Licence, RoadRules, Priority, Lights, Speed, Lanes, Safety, Others, Accidents, Penalties }

    /// <summary>
    /// One theory question. Written for MASAR from the Saudi Traffic Law (Royal Decree M/85 of
    /// 26/10/1428H and its amendments, laws.boe.gov.sa, read 2026-11-30); not taken from any
    /// question bank. In the data the right answer is always Options[0]; the test shuffles them.
    /// </summary>
    public sealed class TheoryQuestion
    {
        public string Id;
        public TheoryTopic Topic;
        public string Text;
        public string[] Options;
        public string Explanation;
        /// <summary>Article or violations table of the Traffic Law.</summary>
        public string Source;
        /// <summary>The law's own wording of the rule (Arabic). Shown under the explanation in both languages.</summary>
        public string LawText;
        /// <summary>The Arabic of Text, Options (same order) and Explanation, from TheoryBankArabic.</summary>
        public string TextAr, ExplanationAr;
        public string[] OptionsAr;

        /// <summary>The question in the UI language.</summary>
        public string ShownText => Loc.Pick(Text, TextAr);
        /// <summary>Option i (data order: 0 is right) in the UI language.</summary>
        public string ShownOption(int i) => Loc.Arabic && OptionsAr != null && i < OptionsAr.Length ? OptionsAr[i] : Options[i];
        public string ShownExplanation => Loc.Pick(Explanation, ExplanationAr);
        public string ShownSource => TheoryBank.LocalSource(Source);
    }

    /// <summary>
    /// The theory course and test content (M5-2). Every rule is cited in docs/research/DRIVING_TEST.md.
    /// The official test format is not published (the General Directorate of Traffic sets it), so the
    /// test's size and pass mark are MASAR's: <see cref="TestLength"/> questions, <see cref="PassMark"/> to pass.
    /// </summary>
    public static class TheoryBank
    {
        public const int TestLength = 20;
        public const int PassMark = 16;

        public static string TopicTitle(TheoryTopic t)
        {
            switch (t)
            {
                case TheoryTopic.Licence: return Loc.T("Licences and documents");
                case TheoryTopic.RoadRules: return Loc.T("Rules of the road");
                case TheoryTopic.Priority: return Loc.T("Priority and junctions");
                case TheoryTopic.Lights: return Loc.T("Lights and visibility");
                case TheoryTopic.Speed: return Loc.T("Speed limits");
                case TheoryTopic.Lanes: return Loc.T("Lanes and overtaking");
                case TheoryTopic.Safety: return Loc.T("Safety in the car");
                case TheoryTopic.Others: return Loc.T("Pedestrians, school buses, emergencies");
                case TheoryTopic.Accidents: return Loc.T("Accidents");
                case TheoryTopic.Penalties: return Loc.T("Fines and penalties");
                default: return t.ToString();
            }
        }

        static TheoryBank()
        {
            foreach (var q in All)
            {
                if (!TheoryBankArabic.ById.TryGetValue(q.Id, out var ar)) continue;
                q.TextAr = ar.Text; q.OptionsAr = ar.Options; q.ExplanationAr = ar.Explanation;
            }
        }

        /// <summary>A source line in the UI language: "Traffic Law, Article 57; Table 3" becomes "نظام المرور، المادة 57؛ الجدول 3".</summary>
        public static string LocalSource(string source)
        {
            if (!Loc.Arabic || string.IsNullOrEmpty(source)) return source;
            return source.Replace("Traffic Law, ", "نظام المرور، ").Replace("Article ", "المادة ").Replace("Table ", "الجدول ")
                .Replace("(as amended)", "(بعد التعديل)").Replace("(M/", "(م/").Replace("; ", "؛ ");
        }

        static TheoryQuestion Q(string id, TheoryTopic topic, string text, string[] options, string explanation, string source, string law) =>
            new TheoryQuestion { Id = id, Topic = topic, Text = text, Options = options, Explanation = explanation, Source = source, LawText = law };

        public static readonly TheoryQuestion[] All =
        {
            // ---------------------------------------------------------------- licences and documents
            Q("lic-before", TheoryTopic.Licence,
                "Can you drive a car on the road before you have a driving licence?",
                new[] { "No. Driving before you have the licence is forbidden", "Yes, if someone with a licence sits beside you", "Yes, on quiet roads", "Yes, for up to one month" },
                "Nobody may drive any vehicle before getting the licence the law requires. Driving without one is in violations table 1.",
                "Traffic Law, Article 32; Table 1",
                "يحظر على أي شخص قيادة أي مركبة قبل الحصول على رخصة القيادة اللازمة"),
            Q("lic-age-private", TheoryTopic.Licence,
                "What is the minimum age for a private driving licence?",
                new[] { "18 years", "16 years", "17 years", "21 years" },
                "A private licence (and a motorcycle licence) needs the applicant to have completed 18 years.",
                "Traffic Law, Article 36 (1)",
                "إتمام سن الثامنة عشرة لرخصة القيادة الخاصة وقيادة الدراجات الآلية"),
            Q("lic-age-public", TheoryTopic.Licence,
                "What is the minimum age for a public driving licence (and for public-works vehicles)?",
                new[] { "20 years", "18 years", "19 years", "25 years" },
                "A public licence and a licence for public-works vehicles need the applicant to have completed 20 years.",
                "Traffic Law, Article 36 (2)",
                "إتمام سن العشرين لرخصة القيادة العامة وقيادة مركبات الأشغال العامة"),
            Q("lic-temporary", TheoryTopic.Licence,
                "Who can get a temporary driving permit, and for how long at most?",
                new[] { "Someone who has completed 17, for up to one year", "Someone who has completed 16, for up to two years", "Someone who has completed 17, for up to three months", "Nobody: there is no temporary permit" },
                "As an exception to the age of 18, a temporary permit of no more than one year may be given to someone who has completed 17, under conditions set by the regulations.",
                "Traffic Law, Article 39",
                "يجوز منح ترخيص مؤقت لا تزيد مدته على سنة لمن أتم سن السابعة عشرة من العمر"),
            Q("lic-validity", TheoryTopic.Licence,
                "How long is a private driving licence valid?",
                new[] { "Ten years", "Five years", "Three years", "For life" },
                "Private licences and motorcycle licences are valid for ten years; the other kinds of licence for five.",
                "Traffic Law, Article 41",
                "تكون مدة صلاحية رخص القيادة الخاصة ورخص قيادة الدراجات الآلية عشر سنوات"),
            Q("lic-carry", TheoryTopic.Licence,
                "A security officer asks to see your driving licence. Which is true?",
                new[] { "You must show it. The officer may look at it but may not keep it", "You may refuse if you are not in a hurry", "The officer keeps it until you pay any fines", "You only need to show it after an accident" },
                "A driver must carry a valid licence. A security officer may ask to see it but may not hold on to it. Not carrying the licence is in Table 3, and refusing to show your documents is a violation too.",
                "Traffic Law, Article 33; Table 3",
                "يجب على السائق أن يحمل رخصة قيادة سارية المفعول عند قيادته للمركبة، ولرجل الأمن حق طلب إبرازها للاطلاع عليها، وليس له حجزها"),
            Q("lic-pawn", TheoryTopic.Licence,
                "Can you leave your driving licence with someone as a guarantee, for example for a loan?",
                new[] { "No. Holding or pawning a driving licence is forbidden", "Yes, with a written agreement", "Yes, for up to 30 days", "Only with a family member" },
                "A driving licence may not be held by anyone else, pawned or taken as a pledge.",
                "Traffic Law, Article 46",
                "يحظر حجز رخصة القيادة لدى الغير، أو رهنها، أو ارتهانها"),
            Q("lic-foreign", TheoryTopic.Licence,
                "For how long can a visitor drive on a recognised foreign or international licence?",
                new[] { "One year from entering the Kingdom, or until it expires if that is sooner", "Three months from entering the Kingdom", "As long as the licence is valid", "It cannot be used at all" },
                "A recognised foreign or international licence can be used for one year from the holder's entry into the Kingdom, or until it expires, whichever comes first.",
                "Traffic Law, Article 42",
                "تحدد مدة استخدام رخصة القيادة الدولية والأجنبية المعترف بها بسنة واحدة من تاريخ دخول حاملها إلى المملكة أو انتهاء فترة صلاحيتها، أيهما أقرب"),
            Q("lic-lend", TheoryTopic.Licence,
                "You let a friend who has no driving licence drive your car. What does the law say?",
                new[] { "You can be fined, and you share the liability for any accident they cause", "Nothing, if you are in the car with them", "Only your friend is responsible", "It is allowed on private land and in car parks" },
                "An owner or person in charge of a vehicle who lets someone without a licence drive it is fined, and if an accident results, shares the financial liability as the court decides.",
                "Traffic Law, Article 77",
                "إذا سمح مالك المركبة ... لشخص آخر ليست لديه رخصة قيادة بقيادة المركبة؛ فيعاقب بغرامة مالية ... وإذا نتج من ذلك حادث مروري فيكون متضامنا معه في المسئولية المادية"),
            Q("lic-test", TheoryTopic.Licence,
                "Which is one of the conditions for getting a driving licence?",
                new[] { "Passing the driving test", "Owning a car", "Having a guarantor", "Living in the city where you apply" },
                "The conditions include the age, being free of illnesses that prevent driving, passing the driving test set by the regulations, paying the fees and paying any outstanding traffic fines.",
                "Traffic Law, Article 36 (7)",
                "اجتياز اختبار القيادة، وتحدد اللائحة الاختبار الخاص بكل رخصة وشروط أدائه"),
            Q("lic-fines-first", TheoryTopic.Licence,
                "You have unpaid traffic fines. Can you get or renew a driving licence?",
                new[] { "Not until the outstanding traffic fines are paid", "Yes, the fines are added to the licence fee later", "Yes, fines do not affect licences", "Only if the fines are under SAR 1,000" },
                "Paying any traffic fines from earlier violations is a condition for a licence, and for its renewal.",
                "Traffic Law, Article 36 (9); Article 44",
                "تسديد الغرامات المرورية المترتبة على مخالفات سابقة، إن وجدت"),

            // ---------------------------------------------------------------- rules of the road
            Q("road-right", TheoryTopic.RoadRules,
                "On which side of the road do vehicles drive in Saudi Arabia?",
                new[] { "The right", "The left", "Either side on wide roads", "The middle lane unless overtaking" },
                "The direction of travel on the roads is the right-hand side.",
                "Traffic Law, Article 53",
                "جهة السير على الطرق هي الجهة اليمنى"),
            Q("road-everyone", TheoryTopic.RoadRules,
                "Which general principle does the Traffic Law set for using the road?",
                new[] { "The road is for everyone, and the rights of others using it must be respected", "Faster vehicles have priority", "Cars come before pedestrians", "The bigger vehicle goes first" },
                "Article 50 opens the rules of the road: the road is for everyone, and the rights of its other users must be respected.",
                "Traffic Law, Article 50",
                "الطريق للجميع، وتجب مراعاة حقوق الآخرين من مستخدميه"),
            Q("road-signs", TheoryTopic.RoadRules,
                "What is the status of road markings, reflectors and traffic signs?",
                new[] { "They are part of the law, and drivers must obey them", "They are advice only", "They only apply at night", "They only apply to heavy vehicles" },
                "The markings, reflectors and signs attached to the law are part of it. Drivers must follow them and the instructions of the authorities.",
                "Traffic Law, Article 51",
                "تعد علامات الطريق والعاكسات والشاخصات الملحقة بهذا النظام جزءا منه، ويجب على السائق التقيد بها"),
            Q("road-tamper", TheoryTopic.RoadRules,
                "A traffic sign is blocking your view of a shop. Can you move or cover it?",
                new[] { "No. Damaging, moving or tampering with signs is forbidden", "Yes, if you put it back", "Yes, if it is on your property line", "Yes, with a note to the municipality" },
                "It is forbidden to damage, tamper with or move road markings, reflectors and signs, or to do anything that makes them less clear.",
                "Traffic Law, Article 52; Table 6",
                "يحظر إتلاف علامات الطريق والعاكسات والشاخصات، أو العبث بها، أو نقلها"),
            Q("road-red", TheoryTopic.RoadRules,
                "The traffic light ahead shows red. What must you do?",
                new[] { "Stop before the stop line and wait for green", "Go on if the junction looks clear", "Slow down and go through carefully", "Sound the horn and continue" },
                "Crossing a traffic light while it is red is one of the most serious violations. Royal Decree M/70 (1437H) moved it to Table 6: a fine of SAR 3,000–6,000, and the vehicle is impounded.",
                "Traffic Law, Table 6 (M/70); Article 68 (6)",
                "تجاوز إشارة المرور الضوئية أثناء الضوء الأحمر"),
            Q("road-police", TheoryTopic.RoadRules,
                "A police officer is directing traffic at a junction where the lights are working. Whom do you obey?",
                new[] { "The officer: their hand signals take priority over the traffic lights", "The traffic lights", "Whichever lets you go first", "The car in front of you" },
                "Drivers must follow the hand signals of a security officer organising traffic, and give them priority over the traffic lights.",
                "Traffic Law, Table 1",
                "عدم التقيد بإشارات رجل الأمن اليدوية عند تنظيمه للحركة وعدم إعطاء إشارته الأولوية على الإشارات الضوئية"),
            Q("road-checkpoint", TheoryTopic.RoadRules,
                "You reach a security checkpoint with a sign telling drivers to stop. What must you do?",
                new[] { "Stop", "Slow down and drive through if nobody waves", "Stop only at night", "Flash your lights and continue" },
                "Not stopping at a checkpoint or security patrol when there is an instruction or a sign to stop is a violation (Table 6 since M/70).",
                "Traffic Law, Table 6 (M/70)",
                "عدم الوقوف عند نقاط التفتيش أو الدوريات الأمنية عند وجود توجيه أو علامة توجب الوقوف"),

            // ---------------------------------------------------------------- priority and junctions
            Q("pri-stop", TheoryTopic.Priority,
                "What must you do at a STOP sign?",
                new[] { "Come to a complete stop", "Slow down, and stop only if a car is coming", "Stop only at night", "Sound the horn and go" },
                "Not stopping completely at a STOP sign is in violations table 1, even when the road looks clear.",
                "Traffic Law, Table 1",
                "عدم الوقوف تماماً عند إشارة (قف)"),
            Q("pri-giveway", TheoryTopic.Priority,
                "You reach a give-way sign and cars are passing on the road that has priority. What must you do?",
                new[] { "Stop completely and let them pass", "Merge between them quickly", "Flash your lights so they let you in", "Continue: give-way signs are advisory" },
                "At a give-way sign, when vehicles are passing on the road that has priority, you must give way by stopping completely.",
                "Traffic Law, Table 1",
                "عدم إعطاء أفضلية بالوقوف وقوفاً تاماً عند إشارة (أمامك أفضلية) في حالة مرور مركبات على الطريق المعطى له الأفضلية"),
            Q("pri-right", TheoryTopic.Priority,
                "Two cars reach a junction of equal roads at the same time, and there are no priority signs. Who goes first?",
                new[] { "The car coming from the right", "The car coming from the left", "The faster car", "The bigger car" },
                "At a junction of equal priority with no priority signs, a car arriving at the same time must give way to the car coming from the right.",
                "Traffic Law, Table 1",
                "عدم إعطاء الأفضلية للسيارة القادمة من اليمين عند الوصول إلى تقاطع متساوي الأفضليات في آن واحد وعندما لا يكون هناك إشارات أولوية"),
            Q("pri-main", TheoryTopic.Priority,
                "You are joining a main road at a junction with no priority sign. Who has priority?",
                new[] { "The vehicles on the main road", "You, because you are turning", "Whoever arrives first", "The vehicle on the left" },
                "Where there is no priority sign, vehicles on the main road have priority.",
                "Traffic Law, Table 1",
                "عدم إعطاء الأفضلية للسيارات التي على الطريق الرئيسي في حالة عدم وجود إشارة أفضلية"),
            Q("pri-roundabout", TheoryTopic.Priority,
                "At a roundabout without traffic lights or a police officer, who has priority?",
                new[] { "The vehicles already inside the roundabout", "The vehicles entering it", "The vehicles on the bigger road", "Whoever sounds the horn first" },
                "Where there are no lights and no officer directing traffic, vehicles outside a roundabout must give way to those inside it.",
                "Traffic Law, Table 1",
                "عدم إعطاء الأفضلية للسيارات التي بداخل الدوار من قبل السيارات التي خارجه في حالة عدم وجود إشارات ضوئية أو رجل أمن يوجه السير"),
            Q("pri-emergency", TheoryTopic.Priority,
                "An ambulance on an emergency call comes up behind you. What does the law say?",
                new[] { "Emergency vehicles on duty have priority: give way to them", "Keep your speed; it can overtake when it is safe", "Stop at once in your lane", "Only give way if it is a police car" },
                "Emergency vehicles on duty and official convoys have priority. Not giving way to them is in Table 2. Their drivers must still drive safely.",
                "Traffic Law, Article 54; Table 2",
                "أفضلية المرور لمركبات الطوارئ أثناء مباشرة مهماتها، والمواكب الرسمية"),
            Q("pri-rules", TheoryTopic.Priority,
                "Not respecting the rules of priority is...",
                new[] { "A traffic violation (Table 3)", "Only a matter of manners", "Only fined after an accident", "Allowed when you are in a hurry" },
                "Table 3 lists not respecting the rules of priority as a violation, apart from the specific priority items in Table 1.",
                "Traffic Law, Table 3",
                "عدم مراعاة قواعد الأفضلية"),
            Q("pri-junction-org", TheoryTopic.Priority,
                "You want to turn left at a junction where the left lane is marked for left turns. You are in the right lane. What do you do?",
                new[] { "Follow the junction's lane arrangement: get into the left lane early, or go on and turn later", "Turn left from the right lane if it is clear", "Stop in the right lane until you can cut across", "Use the hazard lights and turn" },
                "Not following the traffic arrangements at junctions is in Table 2. Turning across lanes is also dangerous for the cars beside you.",
                "Traffic Law, Table 2",
                "عدم التقيد بتنظيمات السير عند تقاطعات الطرق"),

            // ---------------------------------------------------------------- lights and visibility
            Q("light-poor", TheoryTopic.Lights,
                "It is dusty and visibility is poor. What does the law require?",
                new[] { "Use the lights needed to see and be seen", "Turn on the hazard lights and keep driving fast", "Lights are only needed at night", "Follow the car ahead closely to keep track of it" },
                "Not using the necessary lights while driving, or in weather where visibility is poor, is in violations table 1.",
                "Traffic Law, Table 1",
                "عدم استخدام الأنوار اللازمة عند السير أو في الأحوال الجوية التي تكون فيها الرؤية غير واضحة"),
            Q("light-tunnel", TheoryTopic.Lights,
                "You drive into a tunnel in the middle of the day. What about your headlights?",
                new[] { "Turn them on: driving in a tunnel without lights is a violation", "Leave them off: it is daytime", "Turn them on only if the tunnel is longer than 1 km", "Flash them at the entrance" },
                "Driving a vehicle inside tunnels without its lights on is in violations table 1.",
                "Traffic Law, Table 1",
                "قيادة المركبة داخل الأنفاق بدون إضاءة أنوارها"),
            Q("light-equipment", TheoryTopic.Lights,
                "Your car's brake lights or headlights do not work. Can you drive it on the road?",
                new[] { "No. Driving without necessary equipment such as brakes and lights is a violation, and the car can be impounded", "Yes, in the daytime", "Yes, if you drive slowly", "Yes, until the next inspection" },
                "Driving a vehicle without the necessary equipment, such as brakes and lights, in a way that endangers public safety is in Table 1, with the vehicle impounded until it is fixed.",
                "Traffic Law, Table 1",
                "قيادة مركبة بدون توافر التجهيزات اللازمة مثل المكابح والأنوار أو ما في حكمها مما يعرض السلامة العامة للخطر"),
            Q("light-view", TheoryTopic.Lights,
                "You want to hang a large decoration inside the windscreen. What does the law say?",
                new[] { "Putting things in the car that block the driver's view is a violation", "Anything is allowed inside the car", "It is allowed if it is transparent", "It is allowed below 60 km/h" },
                "Placing barriers inside the vehicle that block the driver's view is in Table 3.",
                "Traffic Law, Table 3",
                "وضع حواجز داخل المركبة تعيق رؤية السائق"),

            // ---------------------------------------------------------------- speed
            Q("spd-from", TheoryTopic.Speed,
                "On a road with a limit of 120 km/h or less, from what excess is speeding fined under Table 8?",
                new[] { "More than 10 km/h over the limit", "Any amount over the limit", "More than 20 km/h over", "More than 25 km/h over" },
                "Table 8 (added by Royal Decree M/115, 1439H) fines speeding on roads limited to 120 km/h or less from more than 10 km/h over the limit. Driving within the limit is still the rule.",
                "Traffic Law, Table 8 (M/115)",
                "التجاوز بأكثر من 10 كلم/ساعة إلى 20 كلم/ساعة"),
            Q("spd-140", TheoryTopic.Speed,
                "On a road with a limit of 140 km/h, from what excess is speeding fined?",
                new[] { "More than 5 km/h over the limit", "More than 10 km/h over", "More than 20 km/h over", "Only above 160 km/h" },
                "On 140 km/h roads Table 8 starts at more than 5 km/h over: SAR 300–500.",
                "Traffic Law, Table 8 (M/115)",
                "140 كلم/ ساعة: التجاوز بأكثر من 5 كلم/ساعة إلى 10 كلم/ساعة"),
            Q("spd-band-15", TheoryTopic.Speed,
                "The limit is 80 km/h and you drive at 95 km/h. What fine does Table 8 set?",
                new[] { "SAR 150–300", "No fine", "SAR 300–500", "SAR 800–1,000" },
                "15 km/h over on a road of 120 km/h or less falls in the band \"more than 10 up to 20 km/h\": SAR 150–300.",
                "Traffic Law, Table 8 (M/115)",
                "التجاوز بأكثر من 10 كلم/ساعة إلى 20 كلم/ساعة: 150 - 300"),
            Q("spd-band-25", TheoryTopic.Speed,
                "The limit is 100 km/h and you drive at 125 km/h. What fine does Table 8 set?",
                new[] { "SAR 300–500", "SAR 150–300", "SAR 800–1,000", "SAR 1,200–1,500" },
                "25 km/h over falls in the band \"more than 20 up to 30 km/h\": SAR 300–500.",
                "Traffic Law, Table 8 (M/115)",
                "التجاوز بأكثر من 20 كلم/ساعة إلى 30 كلم/ساعة: 300 - 500"),
            Q("spd-band-45", TheoryTopic.Speed,
                "The limit is 60 km/h and you drive at 105 km/h. What fine does Table 8 set?",
                new[] { "SAR 1,200–1,500", "SAR 300–500", "SAR 800–1,000", "SAR 1,500–2,000" },
                "45 km/h over falls in the band \"more than 40 up to 50 km/h\": SAR 1,200–1,500.",
                "Traffic Law, Table 8 (M/115)",
                "التجاوز بأكثر من 40 كلم/ساعة إلى 50 كلم/ساعة: 1200 - 1500"),
            Q("spd-slow", TheoryTopic.Speed,
                "Is driving very slowly, so that you hold up the traffic behind you, a violation?",
                new[] { "Yes, slowing down in a way that obstructs traffic is in Table 4", "No, driving slowly is always safe", "Only on roads above 100 km/h", "Only for trucks" },
                "Driving slowly in a way that obstructs the traffic is in violations table 4.",
                "Traffic Law, Table 4",
                "التباطؤ في السير على نحو يعرقل الحركة"),

            // ---------------------------------------------------------------- lanes and overtaking
            Q("lane-keep", TheoryTopic.Lanes,
                "What does the law say about the lanes marked on the road?",
                new[] { "Keep within the marked lane", "Lane lines only matter at night", "You may drive on a lane line to keep options open", "Lane lines only apply to trucks" },
                "Not keeping within the limits of the lanes marked on the road is in violations table 2.",
                "Traffic Law, Table 2",
                "عدم الالتزام بحدود المسارات المحددة على الطريق"),
            Q("lane-wrong", TheoryTopic.Lanes,
                "Driving in a lane that is not meant for your vehicle, such as a lane reserved for others, is...",
                new[] { "A violation (Table 3)", "Allowed when the lane is empty", "Allowed in heavy traffic", "Allowed for short distances" },
                "Driving in lanes not designated for it is in violations table 3.",
                "Traffic Law, Table 3",
                "القيادة في مسارات غير مخصصة لذلك"),
            Q("lane-overtake-bend", TheoryTopic.Lanes,
                "Where is overtaking forbidden?",
                new[] { "Where overtaking is prohibited, such as on bends and hills", "Only on motorways", "Only at night", "Nowhere, if you are fast enough" },
                "Overtaking in areas where it is forbidden, such as bends and hills, is in violations table 1: you cannot see what is coming.",
                "Traffic Law, Table 1",
                "التجاوز في المناطق التي يمنع فيها التجاوز مثل المنعطفات والمرتفعات"),
            Q("lane-weave", TheoryTopic.Lanes,
                "A driver weaves quickly between cars from lane to lane on a busy road. What is this?",
                new[] { "A violation in Table 1", "Normal driving in traffic", "Allowed if they indicate each time", "Only a violation above 120 km/h" },
                "Weaving quickly between vehicles on public roads is in violations table 1, the most serious of the original tables.",
                "Traffic Law, Table 1",
                "المراوغة بسرعة بين المركبات على الطرق العامة"),
            Q("lane-wrongway", TheoryTopic.Lanes,
                "Driving against the direction of the traffic, for example to reach a U-turn sooner, is...",
                new[] { "A Table 1 violation", "Allowed for short distances", "Allowed with hazard lights on", "Allowed at night when the road is empty" },
                "Driving a vehicle against the direction of traffic is in violations table 1.",
                "Traffic Law, Table 1",
                "قيادة المركبة بالاتجاه المعاكس لحركة السير"),
            Q("lane-drift", TheoryTopic.Lanes,
                "How does the law treat drifting (التفحيط) on public roads?",
                new[] { "As a traffic violation: the first time, the car is impounded for 15 days, a fine, and referral to court", "As a sport, if spectators are behind barriers", "Only a warning the first time", "Only a fine" },
                "Drifting is a traffic violation. The first time: the vehicle is impounded for fifteen days, a fine, and the driver is referred to court for a possible prison sentence. Penalties rise for repeat offences.",
                "Traffic Law, Article 69 (as amended)",
                "يعد التفحيط مخالفة مرورية ... في المرة الأولى حجز المركبة خمسة عشر يوما"),

            // ---------------------------------------------------------------- safety in the car
            Q("safe-belt", TheoryTopic.Safety,
                "Who in the car must wear a seat belt?",
                new[] { "The driver and the passengers", "Only the driver", "Only people in the front", "Only on roads faster than 80 km/h" },
                "Drivers and their passengers must use seat belts while travelling on the roads. Not wearing one is in Table 3.",
                "Traffic Law, Article 57; Table 3",
                "يجب على قائدي المركبات وركابها استخدام أحزمة الأمان"),
            Q("safe-child", TheoryTopic.Safety,
                "How must young children travel in a car?",
                new[] { "In the child seats made for them", "On an adult's lap", "Anywhere in the back seat", "In the front, so the driver can watch them" },
                "Article 57 requires the child safety seats made for children. Not using them is in Table 3.",
                "Traffic Law, Article 57; Table 3",
                "والمقاعد المخصصة للأطفال، أثناء السير على الطرق"),
            Q("safe-phone", TheoryTopic.Safety,
                "Can you hold your mobile phone in your hand while driving?",
                new[] { "No. Using a hand-held phone while driving is a violation", "Yes, at a red light", "Yes, for short calls", "Yes, below 40 km/h" },
                "Using a mobile phone held in the hand while driving is in violations table 3.",
                "Traffic Law, Table 3",
                "استخدام الهاتف المحمول باليد أثناء القيادة"),
            Q("safe-distract", TheoryTopic.Safety,
                "You take your attention off the road to look for something on the back seat while driving. What is this?",
                new[] { "A violation: being busy with something other than the road", "Fine, if the road is straight", "Fine, below 60 km/h", "Fine, if a passenger is watching the road" },
                "Being busy with something other than the road while driving is in violations table 4.",
                "Traffic Law, Table 4",
                "الانشغال بغير الطريق أثناء قيادة المركبة"),
            Q("safe-drugs", TheoryTopic.Safety,
                "Your medicine's leaflet warns not to drive after taking it. What does the law say?",
                new[] { "Driving under the influence of medicines that warn against driving is forbidden, like alcohol and drugs", "It is fine if you feel well", "It is fine for short trips", "Only alcohol is covered by the law" },
                "Driving under the influence of an intoxicant, a drug, or medicines that warn against driving is a violation (Table 7 since M/70: SAR 5,000–10,000 and impounding).",
                "Traffic Law, Table 7 (M/70); Article 68 (7)",
                "قيادة المركبة تحت تأثير مسكر أو مخدر أو عقاقير طبية محذر عن القيادة تحت تأثيرها"),
            Q("safe-horn", TheoryTopic.Safety,
                "Using the horn to greet friends or to hurry the car in front is...",
                new[] { "Misuse of the horn, a violation in Table 3", "Normal and allowed", "Allowed during the day", "Allowed in traffic jams" },
                "Misusing the vehicle's horn is in violations table 3.",
                "Traffic Law, Table 3",
                "إساءة استعمال منبه المركبة"),
            Q("safe-load", TheoryTopic.Safety,
                "You are carrying a load in the back of a pickup. What does the law require?",
                new[] { "Cover it and tie it down", "Nothing, if it is not heavy", "Only a red flag", "Only drive slowly" },
                "Not covering and tying down a load being carried is in violations table 1: a falling load endangers everyone behind.",
                "Traffic Law, Table 1",
                "عدم تغطية وتربيط الحمولة المنقولة"),
            Q("safe-passengers", TheoryTopic.Safety,
                "Can passengers ride in the open back of a pickup?",
                new[] { "No. Carrying passengers in places not made for them is a violation", "Yes, if they hold on", "Yes, at low speed", "Yes, inside the city" },
                "Carrying passengers in parts of the vehicle not meant for them is in violations table 2.",
                "Traffic Law, Table 2",
                "نقل الركاب في الأماكن غير المخصصة لهم في المركبة"),
            Q("safe-slope", TheoryTopic.Safety,
                "You park on a steep street. What must you do?",
                new[] { "Take the precautions needed so the car cannot roll away", "Nothing: the car is in Park", "Leave it in neutral so it can be pushed", "Leave the engine running" },
                "Leaving a vehicle on a sloping road without taking the necessary precautions is in violations table 3. Set the parking brake.",
                "Traffic Law, Table 3",
                "ترك المركبة في طريق منحدر مع عدم اتخاذ الاحتياطات اللازمة"),
            Q("safe-breakdown", TheoryTopic.Safety,
                "Your car breaks down on a main road. What does the law require?",
                new[] { "Take the precautions needed to warn other drivers and keep them safe", "Nothing, if you stay in the car", "Leave the car and walk to get help at once", "Push the car across the road to the median" },
                "Not taking the necessary precautions when stopping a vehicle in an emergency on public roads is in violations table 3.",
                "Traffic Law, Table 3",
                "عدم اتخاذ الاحتياطات اللازمة عند إيقاف المركبة في حالات الطوارئ على الطرق العامة"),
            Q("safe-inspection", TheoryTopic.Safety,
                "Your car is due for its periodic technical inspection. Can you skip it?",
                new[] { "No. Not presenting the vehicle for periodic inspection is a violation", "Yes, if the car runs well", "Yes, for cars under ten years old", "Yes, if you have insurance" },
                "Not presenting the vehicle for its periodic technical inspection is in violations table 3.",
                "Traffic Law, Table 3",
                "عدم تقديم المركبة للفحص الفني الدوري"),
            Q("safe-insurance", TheoryTopic.Safety,
                "Driving a car without an insurance document is...",
                new[] { "A violation (Table 4)", "Allowed if you drive carefully", "Allowed for cars older than five years", "Only a problem after an accident" },
                "Not having an insurance document is in violations table 4.",
                "Traffic Law, Table 4",
                "عدم وجود وثيقة تأمين"),

            // ---------------------------------------------------------------- pedestrians, school buses, others
            Q("oth-schoolbus", TheoryTopic.Others,
                "A school bus has stopped ahead of you to let children get off. What do you do?",
                new[] { "Do not overtake it while it is stopped", "Overtake it quickly before the children cross", "Sound the horn and pass", "Overtake it on the right" },
                "Overtaking school buses while they are stopped to load or unload is forbidden. Since M/70 it is in Table 6: SAR 3,000–6,000.",
                "Traffic Law, Article 56; Table 6 (M/70)",
                "يحظر تجاوز حافلات النقل المدرسي عند توقفها للتحميل أو للتنزيل"),
            Q("oth-ped-place", TheoryTopic.Others,
                "Where must pedestrians walk?",
                new[] { "In the places made for them", "Anywhere, if they are careful", "On the road edge facing traffic", "In the right-hand lane" },
                "Pedestrians must walk in the places set aside for them. Crossing roads outside the places made for them, and ignoring pedestrian signals, are in Table 4.",
                "Traffic Law, Article 55; Table 4",
                "على المشاة السير في الأماكن المخصصة لهم"),
            Q("oth-rail", TheoryTopic.Others,
                "Traffic ahead stops and you would end up standing on a railway crossing. What do you do?",
                new[] { "Wait before the crossing: stopping on railway tracks is a violation", "Drive onto the tracks and wait there", "Stop on the tracks with hazard lights", "Overtake the queue on the shoulder" },
                "Stopping on railway lines is a violation (Table 1 in the original law, Table 5 since M/70).",
                "Traffic Law, Table 1; Table 5 (M/70)",
                "الوقوف على خطوط السكة الحديدية"),
            Q("oth-disabled", TheoryTopic.Others,
                "Can you park in a space marked for people with disabilities if you will only be a minute?",
                new[] { "No, not unless you are allowed to use it", "Yes, for under five minutes", "Yes, if the car park is full", "Yes, with hazard lights on" },
                "Parking in spaces for people with special needs, by anyone else, is in violations table 4.",
                "Traffic Law, Table 4",
                "الوقوف في أماكن وقوف ذوي الاحتياجات الخاصة من غير هذه الفئة المسموح لها"),
            Q("oth-throw", TheoryTopic.Others,
                "Throwing something out of the window of a moving car is...",
                new[] { "A violation (Table 4)", "Allowed for food waste", "Allowed outside the city", "Only a problem on motorways" },
                "Throwing any object out of vehicles while they are moving is in violations table 4.",
                "Traffic Law, Table 4",
                "رمي أية أجسام خارج المركبات أثناء سيرها"),
            Q("oth-park", TheoryTopic.Others,
                "Leaving your car on a public road where parking is not provided, without need, is...",
                new[] { "A violation (Table 4)", "Allowed for up to an hour", "Allowed with hazard lights on", "Allowed at night" },
                "Leaving vehicles on public roads in places not meant for them without need, and parking in places not meant for parking, are in Table 4.",
                "Traffic Law, Table 4",
                "ترك المركبات على الطرق العامة في الأماكن غير المخصصة لها من غير ضرورة"),

            // ---------------------------------------------------------------- accidents
            Q("acc-types", TheoryTopic.Accidents,
                "Into which two kinds does the law divide traffic accidents?",
                new[] { "Minor and serious", "Urban and highway", "Single-car and multi-car", "Day and night" },
                "Traffic accidents are divided into minor accidents and serious accidents. The regulations give the details: a serious accident involves death or injury.",
                "Traffic Law, Article 59; Article 2",
                "تنقسم الحوادث المرورية إلى قسمين: أ - الحادث المروري البسيط. ب - الحادث المروري الجسيم"),
            Q("acc-duty", TheoryTopic.Accidents,
                "You are involved in a traffic accident. What must you do?",
                new[] { "Stop at the scene, report it to the traffic authority, and help the injured as you can", "Drive on if your car still works", "Leave if nobody is hurt and the other driver agrees", "Move the injured into your car and drive away" },
                "Every driver involved in an accident must stop at the scene, report it promptly to the competent authority and give the injured what help they can. Not doing so is punished with a fine and/or prison.",
                "Traffic Law, Article 63",
                "على كل سائق يكون طرفا في حادث مروري أن يوقف المركبة في مكان الحادث، ويبادر بإبلاغ الإدارة المختصة، وأن يقدم المساعدة الممكنة لمصابي الحادث"),
            Q("acc-liability", TheoryTopic.Accidents,
                "When does a traffic accident make the driver liable?",
                new[] { "When it results from negligence, a lack of caution, or not following the regulations", "Only when someone dies", "Only when the driver has no insurance", "Never, accidents are accidents" },
                "A traffic accident creates liability if it results from negligence, a lack of caution, or not following the regulations.",
                "Traffic Law, Article 60",
                "يعد الحادث المروري موجبا للمسئولية إذا نتج من الإهمال، أو قلة الاحتراز، أو عدم مراعاة الأنظمة"),
            Q("acc-injury", TheoryTopic.Accidents,
                "A driver injures or kills a person in an accident through transgression or negligence. What does the law set?",
                new[] { "Up to one year in prison and/or a fine of up to SAR 10,000, without prejudice to private rights", "Only a warning", "Only paying for the car repairs", "Nothing, if they had insurance" },
                "Anyone who destroys a human life, wholly or partly, in a traffic accident through transgression or negligence is punished with up to one year in prison and/or a fine of up to SAR 10,000, without prejudice to private rights.",
                "Traffic Law, Article 62",
                "كل من أتلف نفس إنسان - كلا أو بعضا - في حادث سير متعديا أو مفرطا، يعاقب بالسجن مدة لا تزيد على سنة واحدة، وبغرامة مالية لا تزيد على عشرة آلاف ريال"),
            Q("acc-detain", TheoryTopic.Accidents,
                "An accident causes a death or a serious injury. What can happen to the driver who caused it?",
                new[] { "They can be held for up to 72 hours, which a court can extend, and are released on bail or the required insurance", "Nothing until a court date months later", "They lose their licence for life automatically", "They are held for one week at least" },
                "If an accident causes death or serious bodily injury, the driver who caused it is held for no more than 72 hours (the court may extend this), and must be released when bail or the required insurance document is provided.",
                "Traffic Law, Article 61",
                "وجب إيقاف السائق المتسبب مدة لا تتجاوز اثنتين وسبعين ساعة، وللمحكمة المختصة تمديد هذه المدة"),

            // ---------------------------------------------------------------- fines and penalties
            Q("pen-30days", TheoryTopic.Penalties,
                "You pay a traffic fine within 30 days of the violation. How much do you pay?",
                new[] { "The minimum of the fine's range", "The maximum", "The middle of the range", "Half of the minimum" },
                "A violator may pay the minimum fine within thirty days of the violation being written. After that, the authority makes them pay the maximum.",
                "Traffic Law, Article 73",
                "وللمخالف دفع الحد الأدنى للغرامة ... في مدة أقصاها ثلاثون يوما ... وعلى الإدارة المختصة في حالة عدم التسديد في المدة المقررة إلزام المخالف بدفع الحد الأعلى"),
            Q("pen-object", TheoryTopic.Penalties,
                "You think a violation was written against you by mistake. What can you do?",
                new[] { "Object before the competent court within 30 days", "Nothing: violations are final", "Ignore it until it is cancelled", "Object within one year" },
                "The violator has the right to object to the violation form before the competent court within thirty days, unless they have an excuse the court accepts.",
                "Traffic Law, Article 75",
                "للمخالف حق الاعتراض على أنموذج الضبط أمام المحكمة المختصة، وذلك خلال ثلاثين يوما"),
            Q("pen-points", TheoryTopic.Penalties,
                "What happens when a driver collects too many violation points?",
                new[] { "The driving licence is withdrawn", "The fines double", "Nothing, points are only statistics", "The car is sold at auction" },
                "Each violation carries a number of points by how dangerous it is. The points are recorded, and the licence is withdrawn when the maximum allowed is exceeded.",
                "Traffic Law, Article 76",
                "تسحب رخصة القيادة عند تجاوز الحد الأعلى المسموح به من النقاط"),
            Q("pen-renew", TheoryTopic.Penalties,
                "Your driving licence expired and you renew it late. What is the late fee?",
                new[] { "SAR 100 for each year or part of one, at most SAR 300, charged after 60 days", "SAR 500 at once", "SAR 1,000 for each year", "There is no late fee" },
                "The late renewal fine is SAR 100 for every year or part of a year, up to SAR 300, and it applies once sixty days have passed since the licence expired.",
                "Traffic Law, Article 71",
                "تحدد غرامة التأخير عن تجديد رخص القيادة ورخص السير بمبلغ مائة ريال عن كل سنة أو جزء منها، وبحد أعلى ثلاثمائة ريال"),
            Q("pen-repeat", TheoryTopic.Penalties,
                "A driver keeps repeating violations that endanger public safety. What can the traffic authority do?",
                new[] { "Ask the court to impose a fine above the minimum, prison, or both", "Nothing more than the usual fines", "Confiscate the car at once", "Ban the driver's family from driving" },
                "For repeated violations that endanger public safety, the authority asks the court, within thirty days, to consider a fine above the minimum, prison, or both.",
                "Traffic Law, Article 74",
                "على الإدارة المختصة في حال تكرار المخالفات التي تعرض السلامة العامة للخطر، أن تطلب من المحكمة المختصة ... النظر في توقيع غرامة تزيد على الحد الأدنى، أو إيقاع عقوبة السجن"),
        };

        /// <summary>The questions of a topic, in bank order.</summary>
        public static List<TheoryQuestion> OfTopic(TheoryTopic t)
        {
            var list = new List<TheoryQuestion>();
            foreach (var q in All) if (q.Topic == t) list.Add(q);
            return list;
        }

        /// <summary>
        /// A test of <paramref name="count"/> distinct questions spread over the topics: each topic's
        /// questions are shuffled, then picked one topic at a time in turn, so every topic is asked
        /// before any topic is asked twice. The answers of each question are shuffled too.
        /// </summary>
        public static TheoryTest Draw(int seed, int count = TestLength)
        {
            var rnd = new Random(seed);
            var pools = new List<List<TheoryQuestion>>();
            foreach (TheoryTopic t in Enum.GetValues(typeof(TheoryTopic)))
            {
                var p = OfTopic(t);
                Shuffle(p, rnd);
                if (p.Count > 0) pools.Add(p);
            }
            Shuffle(pools, rnd);
            var picked = new List<TheoryQuestion>();
            for (int round = 0; picked.Count < count; round++)
            {
                bool any = false;
                foreach (var p in pools)
                {
                    if (round >= p.Count) continue;
                    any = true;
                    picked.Add(p[round]);
                    if (picked.Count == count) break;
                }
                if (!any) break;
            }
            Shuffle(picked, rnd);
            var test = new TheoryTest();
            foreach (var q in picked)
            {
                var order = new int[q.Options.Length];
                for (int i = 0; i < order.Length; i++) order[i] = i;
                Shuffle(order, rnd);
                test.Items.Add(new TheoryTest.Item { Question = q, Order = order });
            }
            return test;
        }

        public static void Shuffle<T>(IList<T> list, Random rnd)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }

    /// <summary>A drawn test: questions, the order their options are shown in, and the answers given.</summary>
    public sealed class TheoryTest
    {
        public sealed class Item
        {
            public TheoryQuestion Question;
            /// <summary>Order[shown] = index in Question.Options.</summary>
            public int[] Order;
            /// <summary>Shown index chosen, -1 = not answered.</summary>
            public int Chosen = -1;

            /// <summary>The option shown in place i, in the UI language.</summary>
            public string Shown(int i) => Question.ShownOption(Order[i]);
            public int CorrectShown => Array.IndexOf(Order, 0);
            public bool Answered => Chosen >= 0;
            public bool Correct => Chosen >= 0 && Order[Chosen] == 0;
        }

        public readonly List<Item> Items = new List<Item>();

        public int Score { get { int n = 0; foreach (var i in Items) if (i.Correct) n++; return n; } }
        public int AnsweredCount { get { int n = 0; foreach (var i in Items) if (i.Answered) n++; return n; } }
        public bool Passed => Score >= TheoryBank.PassMark && Items.Count == TheoryBank.TestLength;
    }
}
