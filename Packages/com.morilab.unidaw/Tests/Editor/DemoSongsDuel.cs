using System.Collections.Generic;

namespace UniDAW
{
    /// <summary>
    /// デモ曲 Crimson Duel（オリジナル）：120 BPM・ニ短調の疾走するボス戦。
    /// オクターブで跳ねる 16 分のベース、0xy の裏打ち和音、畳みかけるリード。後半は順序表で全音上へ転調。
    /// </summary>
    public static partial class DemoSongs
    {
        // 既定の 8 楽器の後ろ
        const int CdLead = 8, CdStab = 9;
        const int CdBar = 16;

        /// <summary>16 分で刻むベース：ルートを基本に、オクターブ上と 5 度へ跳ねる。</summary>
        static void DuelBass(Pattern p, int bar, string root, string oct, string fifth, bool first)
        {
            int o = bar * CdBar;
            string[] line = { root, root, oct, root, root, oct, root, fifth };
            for (int i = 0; i < line.Length; i++)
                Put(p, Tri, o + i * 2, line[i], first && i == 0 ? Song.InstBass : -1);
        }

        /// <summary>Pulse 2：裏拍で 0xy の和音を短く。</summary>
        static void DuelStabs(Pattern p, int bar, string root, string arp, bool first)
        {
            int o = bar * CdBar;
            foreach (int r in new[] { 2, 6, 10, 14 })
            {
                Put(p, P2, o + r, root, first && r == 2 ? CdStab : -1, r == 2 ? 11 : 9, arp);
                Put(p, P2, o + r + 1, "===");
            }
        }

        /// <summary>ドラム：キック 0・8・10、スネア 4・12、8 分のハットと確率の 16 分。fill なら最後の拍をスネアで詰める。</summary>
        static void DuelDrums(Pattern p, int bar, bool crash, bool fill)
        {
            int o = bar * CdBar;
            Put(p, Nz, o + 0, crash ? Crash : Kick, crash ? Song.InstCrash : Song.InstKick);
            Put(p, Nz, o + 8, Kick, Song.InstKick);
            Put(p, Nz, o + 10, Kick, Song.InstKick, 11);
            Put(p, Nz, o + 4, Snare, Song.InstSnare);
            foreach (int r in new[] { 2, 6 })
                Put(p, Nz, o + r, Hat, Song.InstHat, 8);
            foreach (int r in new[] { 1, 3, 5, 7, 9, 11 })
                Put(p, Nz, o + r, Hat, Song.InstHat, 4, null, null, 60);
            if (fill)
            {
                foreach (int r in new[] { 12, 13, 14, 15 })
                    Put(p, Nz, o + r, Snare, Song.InstSnare, 9 + (r - 12) * 2);
            }
            else
            {
                Put(p, Nz, o + 12, Snare, Song.InstSnare);
                Put(p, Nz, o + 14, Hat, Song.InstHat, 8);
            }
        }

        // 小節ごとのコード（Pulse 2 のルート / 0xy、ベースのルート / オクターブ / 5 度）
        static readonly (string root, string arp, string bass, string oct, string fifth)[] DuelA =
        {
            ("D-4", "037", "D-2", "D-3", "A-2"),   // Dm
            ("C-4", "047", "C-2", "C-3", "G-2"),   // C
            ("A#3", "047", "A#1", "A#2", "F-2"),   // B♭
            ("A-3", "047", "A-1", "A-2", "E-2"),   // A
        };

        static readonly (string root, string arp, string bass, string oct, string fifth)[] DuelB =
        {
            ("G-3", "037", "G-1", "G-2", "D-2"),   // Gm
            ("D-4", "037", "D-2", "D-3", "A-2"),   // Dm
            ("D#4", "047", "D#2", "D#3", "A#2"),   // E♭（ナポリの II）
            ("A-3", "047", "A-1", "A-2", "E-2"),   // A
        };

        static void DuelBed(Pattern p, (string root, string arp, string bass, string oct, string fifth)[] chords)
        {
            for (int bar = 0; bar < 4; bar++)
            {
                var c = chords[bar];
                DuelBass(p, bar, c.bass, c.oct, c.fifth, bar == 0);
                DuelStabs(p, bar, c.root, c.arp, bar == 0);
                DuelDrums(p, bar, bar == 0, bar == 3);
            }
        }

        /// <summary>リード：（行, 音）の並びを置く。最初の音に楽器を付ける。</summary>
        static void DuelLead(Pattern p, (int row, string note)[] notes, int vol = 13)
        {
            for (int i = 0; i < notes.Length; i++)
                Put(p, P1, notes[i].row, notes[i].note, i == 0 ? CdLead : -1, i == 0 ? vol : -1);
        }

        static Pattern DuelIntro()
        {
            var p = new Pattern(CdBar * 4, "Intro");
            for (int bar = 0; bar < 4; bar++)
            {
                DuelBass(p, bar, "D-2", "D-3", bar == 3 ? "C#3" : "A-2", bar == 0);
                if (bar < 2)
                    foreach (int r in new[] { 0, 4, 8, 12 }) Put(p, Nz, bar * CdBar + r, Hat, Song.InstHat, r == 0 ? 10 : 6);
                else
                    DuelDrums(p, bar, bar == 2, bar == 3);
            }
            // Pulse 2：3 小節目から和音の裏打ち、4 小節目は A で次へつなぐ
            DuelStabs(p, 2, "D-4", "037", true);
            DuelStabs(p, 3, "A-3", "047", false);
            return p;
        }

        static Pattern DuelThemeA()
        {
            var p = new Pattern(CdBar * 4, "A");
            DuelBed(p, DuelA);
            DuelLead(p, new[]
            {
                (0, "D-5"), (2, "D-5"), (3, "F-5"), (4, "A-5"), (7, "G-5"), (8, "F-5"), (10, "E-5"), (11, "F-5"), (12, "D-5"), (14, "A-4"),
                (16, "C-5"), (18, "C-5"), (19, "E-5"), (20, "G-5"), (23, "F-5"), (24, "E-5"), (26, "D-5"), (27, "E-5"), (28, "C-5"), (30, "G-4"),
                (32, "A#4"), (34, "D-5"), (36, "F-5"), (38, "A#5"), (40, "A-5"), (42, "G-5"), (44, "F-5"), (45, "G-5"), (46, "A-5"),
                (48, "A-5"), (56, "G-5"), (57, "F-5"), (58, "E-5"), (59, "C#5"), (60, "E-5"), (62, "A-4"),
            });
            AddFx(p, P1, 48, "435");
            return p;
        }

        static Pattern DuelThemeB()
        {
            var p = new Pattern(CdBar * 4, "B");
            DuelBed(p, DuelB);
            DuelLead(p, new[]
            {
                (0, "G-5"), (2, "A#5"), (4, "D-6"), (6, "C-6"), (7, "A#5"), (8, "A-5"), (10, "G-5"), (12, "A-5"), (14, "A#5"),
                (16, "A-5"), (18, "F-5"), (20, "D-5"), (22, "F-5"), (24, "A-5"), (26, "D-6"), (28, "C-6"), (30, "A-5"),
                (32, "G-5"), (34, "A#5"), (36, "D#6"), (38, "D-6"), (40, "A#5"), (42, "G-5"), (44, "D#5"), (46, "G-5"),
                (48, "C#6"), (50, "A-5"), (52, "E-5"), (54, "C#5"), (56, "A-4"), (60, "C#5"), (61, "E-5"), (62, "G-5"), (63, "A-5"),
            }, 14);
            AddFx(p, P1, 56, "435");
            return p;
        }

        static Pattern DuelBreak()
        {
            var p = new Pattern(CdBar * 4, "Break");
            // ベースは伸ばし、Pulse 2 が 16 分の分散和音でつなぐ。ドラムは半分のテンポ感
            string[] bass = { "D-2", "A#1", "G-1", "A-1" };
            string[][] arps =
            {
                new[] { "D-4", "F-4", "A-4", "D-5" },
                new[] { "D-4", "F-4", "A#4", "D-5" },
                new[] { "D-4", "G-4", "A#4", "D-5" },
                new[] { "C#4", "E-4", "A-4", "C#5" },
            };
            for (int bar = 0; bar < 4; bar++)
            {
                int o = bar * CdBar;
                Put(p, Tri, o, bass[bar], bar == 0 ? Song.InstBass : -1);
                for (int i = 0; i < 16; i++)
                    Put(p, P2, o + i, arps[bar][i % 4], bar == 0 && i == 0 ? CdStab : -1, i % 4 == 0 ? 10 : 7);
                Put(p, Nz, o + 0, bar == 0 ? Crash : Kick, bar == 0 ? Song.InstCrash : Song.InstKick);
                Put(p, Nz, o + 8, Snare, Song.InstSnare, 12);
                foreach (int r in new[] { 4, 12 }) Put(p, Nz, o + r, Hat, Song.InstHat, 6);
            }
            // 最後の小節でリードが上がって次の B へ
            DuelLead(p, new[] { (48, "A-4"), (52, "C#5"), (56, "E-5"), (60, "A-5") }, 11);
            DuelDrums(p, 3, false, true);
            return p;
        }

        static Pattern DuelEnd()
        {
            var p = new Pattern(CdBar * 2, "End");
            Put(p, P1, 0, "D-6", CdLead, 15, "435", "A02");
            Put(p, P2, 0, "D-4", CdStab, 12, "037");
            Put(p, Tri, 0, "D-2", Song.InstBass);
            Put(p, Nz, 0, Crash, Song.InstCrash);
            Put(p, Tri, 24, "===");
            Put(p, P2, 4, "D-4", -1, 6, "037", "A02");
            return p;
        }

        public static Song BuildDuelSong()
        {
            var s = Song.CreateDefault(CdBar * 4);
            s.title = "Crimson Duel";
            s.name = "Crimson Duel";
            s.bpm = 120;
            s.rowsPerBeat = 4;
            s.speed = 6;
            s.keyRoot = 2;
            s.scaleMode = ScaleMode.Minor;

            s.instruments.Add(new Instrument("Duel Lead", "15 13 12 11 | 11 / 7 4 2 0", "", "2 2 1"));
            s.instruments.Add(new Instrument("Duel Stab", "14 10 7 5 3 1 0", "", "0"));

            s.patterns.Clear();
            s.patterns.Add(DuelIntro());   // 0
            s.patterns.Add(DuelThemeA());  // 1
            s.patterns.Add(DuelThemeB());  // 2
            s.patterns.Add(DuelBreak());   // 3
            s.patterns.Add(DuelEnd());     // 4
            // 後半は全音上（ホ短調）へ転調して追い込む（Noise は移調されない）
            s.order = new List<int> { 0, 1, 2, 1, 3, 2, 1, 4 };
            s.orderTranspose = new List<int> { 0, 0, 0, 0, 0, 2, 2, 2 };

            var m = s.mixer;
            m[P1].volumeDb = -1f; m[P1].pan = -0.2f; m[P1].delaySend = 0.12f; m[P1].reverbSend = 0.12f;
            m[P2].volumeDb = 1f; m[P2].pan = 0.4f; m[P2].duck = 0.3f; m[P2].eqLowDb = -4f; m[P2].reverbSend = 0.18f;
            m[Tri].volumeDb = 0f; m[Tri].eqLowDb = 3f; m[Tri].duck = 0.15f;
            m[Nz].volumeDb = -3f; m[Nz].eqHighDb = 1f; m[Nz].reverbSend = 0.05f;
            s.effects.delayBeats = 0.75f;
            s.effects.delayFeedback = 0.2f;
            s.effects.delayPingPong = true;
            s.effects.reverbSize = 0.35f;
            s.effects.sidechainSource = Nz;
            s.effects.duckRelease = 0.15f;

            // マスター：締まったロー、少し明るいハイ、強めのコンプ。目標は大きめの -11 LUFS
            var mc = s.master;
            mc.enabled = true;
            mc.eqLowDb = 1.5f;
            mc.eqHighDb = 1f;
            mc.width = 1.1f;
            mc.compThresholdDb = -16f;
            mc.compRatio = 3f;
            mc.limiter = true;
            mc.ceilingDb = -0.5f;
            mc.targetLufs = -11f;

            s.Validate();
            InstrumentPlace.ConvertCarried(s); // 楽器を「場所の変化点」に揃える
            return s;
        }
    }
}
