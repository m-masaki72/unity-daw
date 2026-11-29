namespace UniDAW.Composer
{
    /// <summary>
    /// どの依頼にも先頭に付ける共通の知識（チップチューンの作法集とお手本のパターン）。
    /// 文面は固定なので、API ではキャッシュの区切りを付けて 2 回目から安く読ませる（依頼の種類をまたいでも共有される）。
    /// 出典：Koji Kondo のインタビュー（open voicing・休符・リズム先行）、Ludomusicology「limited polyphony の作曲戦略」（Famichord・
    /// 高速アルペジオ・チャンネル共有）、FamiTracker / NESdev / Hugi のトラッカー技法（エコー・ドラムの優先順位・三角波キック・
    /// デューティの動き）、Hooktheory の Mega Man 2 分析（順次進行のベース・借用和音・Phrygian）。
    /// </summary>
    public static class ClaudeKnowledge
    {
        public const string Text =
            "# Chiptune craft reference (shared by every UniDAW request)\n" +
            "Background knowledge for writing good chip music. Apply what fits the request and the song in the context; " +
            "the request's own instructions and output format always win. Notes are monophonic per channel " +
            "(one note at a time; a new note ends the previous one).\n\n" +

            "## Core principles\n" +
            "- Rhythm first: a strong, simple rhythmic idea (a hi-hat groove, a bass riff) carries a chip tune; melody and harmony are built on it.\n" +
            "- Maximum expression from minimal sound: every channel has one clear job at any moment. Silence is a tool; rests make the parts around them " +
            "stand out (when the bass rests the lead pops, when the lead rests the drums and countermelody speak).\n" +
            "- Open voicing: square waves are rich in harmonics, so wide intervals between voices (4ths, 5ths, 6ths, 10ths) sound clearer than close " +
            "thirds and seconds. Three voices spread wide sound bigger than they are.\n" +
            "- Repetition with variation: loops are heard many times, so a short memorable idea repeated and varied (pitch, rhythm, ending, " +
            "number of repeats) beats a long through-composed line.\n" +
            "- Fit the scene: tempo, mode and density must match what the player is doing (see Scene recipes).\n\n" +

            "## Arranging few channels\n" +
            "- Typical roles: pulse 1 = lead, pulse 2 = harmony / countermelody / echo / arpeggio, triangle = bass, noise = drums. Roles may swap per " +
            "section (pulse 2 takes the lead in a B section while pulse 1 harmonises; the triangle carries the melody in a sparse dungeon theme).\n" +
            "- Implied harmony (Famichord): with three pitched voices, drop the 5th of the chord: bass on the root, the two pulses on the 3rd and 7th " +
            "(or 3rd and root an octave+ apart). The ear fills in the rest.\n" +
            "- Fast arpeggio: a channel cycling chord tones every row (or faster) stands in for a full chord of any size (add 7ths, 9ths, sus). " +
            "Order root-3rd-5th(-7th) upward or bounce up and down; keep it in the harmony channel's mid register, below the lead.\n" +
            "- Echo: copy the lead onto pulse 2 delayed 2-4 rows (a dotted 8th = 3 rows at 4 rows per beat is classic) at about half volume. " +
            "Cut or shorten echo notes that would sound against a new chord. Single-channel echo: in a line with gaps (C _ E _ G _), " +
            "fill each gap with the previous note at low volume (C c E e G g).\n" +
            "- Octave doubling: pulse 2 plays the lead an octave above or below (different duty) for climaxes; unison doubling only makes it louder.\n" +
            "- Countermelody: move when the lead holds, hold when the lead moves (complementary rhythm); prefer contrary or oblique motion, " +
            "parallel 3rds / 6ths only for short harmonised passages. Answer the lead's phrase ends (call and response).\n" +
            "- Channel sharing (compound melody): one channel alternates between a low bass note on the beat and higher chord tones or melody " +
            "on the off-beats; the register gap makes it sound like two parts.\n" +
            "- Sacrifice background parts: when a channel is needed for something important, drop the least important part rather than cramming.\n" +
            "- Density map: not every channel plays all the time. Thin out for verses / intros, add the countermelody or arpeggio for the return " +
            "of the theme, everything at the climax.\n\n" +

            "## Harmony\n" +
            "- Harmonic rhythm: usually one chord per bar; two per bar to push into a cadence or in slow pieces; one chord per two bars in very fast " +
            "battle tunes (the riff carries the motion).\n" +
            "- Chord tones (root / 3rd / 5th / 7th) on strong beats; passing and neighbour tones on weak rows; an appoggiatura (non-chord tone on the " +
            "beat resolving by step) for expressive moments.\n" +
            "- Game-music progressions: I-V-vi-IV and vi-IV-V-I (bright); IV-V-iii-vi (the 'royal road', emotional J-game sound); " +
            "i-bVI-bVII-i (Aeolian, heroic minor); i-bVII-bVI-V (Andalusian, dramatic, Castlevania-like); bVI-bVII-I (victorious cadence into major); " +
            "i-iv-V-i with harmonic minor (castle, baroque); i-IV in Dorian (cool, Mega Man-like); i-bII in Phrygian (menace, final stages).\n" +
            "- Colour: borrowed chords (iv in major, bVI / bVII), secondary dominants (V/V, V/vi), sus4 resolving to 3, inversions so the bass moves " +
            "by step, a pedal bass under changing chords to build tension, chromatic mediants (I-bVI, I-bIII) for heroic surprises.\n" +
            "- Key change for a lift: up a whole step (or a minor 3rd) for the final repeat of a theme; then the loop must lead back to the original key.\n\n" +

            "## Melody\n" +
            "- Build from a 1-2 bar motif with a distinctive rhythm and a narrow range (4-6 notes). Develop it: repeat it, sequence it up or down a " +
            "step, vary the ending, invert the contour, extend the last repetition.\n" +
            "- Phrases in 2+2 or 4+4 bars (question / answer): the question ends on an unstable tone (2nd, 5th, 7th or over V), the answer on the tonic " +
            "or 3rd. Give each 8 bars one peak note, placed around the 3/4 point, and approach it by step or a prepared leap.\n" +
            "- After a leap, step back in the opposite direction. Mix note values: 16th-note runs against held notes; avoid long strings of equal notes.\n" +
            "- Broken-chord melodies (arpeggiated figures in the lead) work well because the lead must imply the harmony itself.\n" +
            "- Pickup notes (1-3 notes before the bar line) drive phrases forward; syncopation (notes on the 'and', ties over the beat) adds energy; " +
            "end phrases on a long note and leave a breath (a rest of a beat or more) before the next.\n" +
            "- Register: lead mostly C4-C6 (MIDI 60-84); harmony below the lead and at least a 3rd away; never let the harmony cross above the lead " +
            "for long.\n\n" +

            "## Bass (triangle)\n" +
            "- NES bass sits higher than in band music: C2-C4 (MIDI 36-60) is clear; dip to E1 (28) for weight on roots only. The triangle has no " +
            "volume control, so accents come from rhythm and note length, not dynamics.\n" +
            "- Patterns: octave bounce (root / octave in 8ths), root-5th-octave arpeggios, walking lines by step (inversions), pedal tones, and the " +
            "classic 'quick low note then chord tones higher up' that fills harmony too. Short punctuating notes groove better than legato ones.\n" +
            "- Lock to the kick: bass notes start with the kick hits; approach the next chord root by a chromatic or scale step on the last 8th of the bar.\n" +
            "- When pulse 2 is busy with echo, make the bass busier and higher to fill the space.\n" +
            "- The triangle can double as a kick: a bass instrument with a falling arpeggio macro makes every bass note thump (see Instruments).\n\n" +

            "## Drums (noise, plus DPCM)\n" +
            "- One hit per row on noise. Write the hats first, then overwrite with higher-priority hits: crash > toms > kick > snare > hat.\n" +
            "- Grooves (4 rows per beat; rows of one bar 0-15): rock = kick 0 8, snare 4 12, hats on every off-8th (2 6 10 14); push = add kick on 6 or " +
            "10 or 14; four-on-the-floor = kick 0 4 8 12, open hat 2 6 10 14; half-time = kick 0, snare 8; driving battle = kick 0 3 6 8 11 14 or a " +
            "galloping 16th hat with kick on 0 and 8; ghost snares (quiet) on 7 or 13 for swing.\n" +
            "- Fills in the last bar of a 4 or 8 bar phrase: snare / tom runs that accelerate (8ths then 16ths), high tom to low tom, landing with a " +
            "crash on the next downbeat. Small fills (one beat) at the end of every 2nd bar keep long loops alive.\n" +
            "- Swing / shuffle: with 4 rows per beat play 3+1 rows; true triplets need 3 or 6 rows per beat.\n" +
            "- DPCM: sampled kick and snare (sometimes toms or bass hits) on DPCM, hats and cymbals stay on noise; triangle bass and a DPCM kick can sound " +
            "together. DPCM output lowers the triangle and noise volume on hardware.\n\n" +

            "## Instruments (macros; values per tick)\n" +
            "- Pulse duty: 0 = 12.5% thin / nasal (distant, reedy), 1 = 25% (classic bright lead), 2 = 50% hollow and full (flute, soft lead, bass). " +
            "3 = 75% sounds like 25%, use it only for variation. A duty change at the attack makes notes livelier: \"1 2\" (25% then 50%) for a strong " +
            "guitar-like pluck, \"0 0 1\" for a snappy attack; cycling \"0 1 2 1\" gives a phasing sweep.\n" +
            "- Volume shapes: pluck / piano \"15 12 10 9 8 | 7\" (fast decay then hold); guitar \"15 11 9 | 8 / 6 4 2 0\"; violin / flute (late attack) " +
            "\"6 9 11 | 12 / 9 6 3 0\"; pad \"3 5 7 9 | 10 / 7 4 2 0\"; staccato \"15 13 9 5 0\"; echo or harmony = the lead's shape at about half volume. " +
            "A lead around 10-12 instead of 15 is less shrill; two pulses on the same pitch add up in loudness.\n" +
            "- Arpeggio macro (semitones): \"| 0 4 7\" major / \"| 0 3 7\" minor chord on one note (buzzy on long notes; \"| 0 0 4 4 7 7\" is smoother); " +
            "\"12 0\" an octave blip on the attack; \"| 0 12\" an octave trill. Triangle kick-bass: \"12 8 4 0\" (or \"16 12 8 4 0\" for a harder hit).\n" +
            "- Pitch macro (1/16 semitone per tick, accumulated): delayed vibrato \"0 0 0 0 0 0 0 0 | 2 2 -2 -2 -2 -2 2 2\" (about a quarter tone, " +
            "starting after a held note settles); a fall at release \"/ -4 -8 -16 -16\"; a scoop up into the note \"-16 4 4 4 4\".\n" +
            "- Noise: kick = a low noise pitch with a short loud envelope (\"15 10 4 0\"); snare = mid pitch, \"15 13 11 9 7 0\"; closed hat = high pitch, " +
            "\"10 4 0\"; open hat / cymbal = high pitch, \"12 10 8 6 4 2 0\"; duty 1 (short mode) for metallic or buzzy hits.\n" +
            "- VRC6: pulses have duty 0-7 (6.25%-50%, 7 = square), so slow duty sweeps are smooth; the sawtooth is a fat bass or a brassy lead. " +
            "Use the extra channels for pads, countermelodies or echo, not more unison.\n" +
            "- N163 / Game Boy Wave: the 32-step wave sets the timbre (sine-ish for flute and sub bass, square-ish for organ, saw-ish for strings). " +
            "Game Boy has no triangle, so the Wave channel plays the bass; only pulse 1 has a hardware sweep.\n\n" +

            "## Mixing\n" +
            "- The lead is centred and loudest; harmony 3-6 dB below; echo about half the lead; triangle centred (balance it only with its fader); " +
            "drums present but under the lead.\n" +
            "- Pan the two pulses apart (about +-0.2-0.4) when they play different parts; pan an echo opposite the lead for width. Keep bass and kick centred.\n" +
            "- Duck pads and harmony gently from the kick; a little reverb on the lead and echo only, never on the bass.\n\n" +

            "## Scene recipes\n" +
            "- Overworld / field: major or Mixolydian, 120-150 BPM, bouncy syncopated lead, octave bass, rock groove, bright duty 1 lead.\n" +
            "- Dungeon / cave: minor or Phrygian, 80-120 BPM, sparse, many rests, ostinato bass or arpeggio, echo, soft duty 2 lead, few drums.\n" +
            "- Battle: minor, 140-170 BPM, 16th-note ostinato in the harmony, driving 8th bass, syncopated kicks.\n" +
            "- Boss / final: 160-190 BPM, harmonic minor or Phrygian, fast arpeggios, chromatic riffs, pedal bass, the main motif reworked in minor; " +
            "an intro of 2-4 bars, then a loop that builds and hands back.\n" +
            "- Castle: harmonic minor, baroque sequences and counterpoint (pulses in imitation), walking bass.\n" +
            "- Town / home: major, 90-120 BPM, relaxed, shuffle or 6/8, gentle pad-like harmony, light drums.\n" +
            "- Sad / ending: slow, suspensions and appoggiaturas, held notes with delayed vibrato, sparse bass, drums dropped.\n" +
            "- Jingles (victory, game over): 1-4 bars, a clear cadence (bVI-bVII-I for victory), no loop.\n" +
            "- Loop form: intro (optional) - A (8 or 16 bars) - B (contrast: different register, density or chord region, e.g. relative major or IV) - " +
            "A' (varied or climaxed) - a turnaround bar (V, bVII or a drum fill) that leads back to the loop start.\n\n" +

            "## Example pattern (format reference; C minor, 120 BPM, 4 rows per beat, 64 rows = 4 bars)\n" +
            "Chords: Cm @0, G# @16, A# @32, G @48 (i-bVI-bVII-V).\n" +
            "ch0 Pulse 1 (lead): 0+2 G4(67), 2+2 C5(72), 4+3 D#5(75), 7+1 D5(74), 8+2 C5(72), 10+2 G4(67), 12+4 D5(74), " +
            "16+2 C5(72), 18+2 D#5(75), 20+3 G#5(80), 23+1 G5(79), 24+4 D#5(75), 28+2 D5(74), 30+2 C5(72), " +
            "32+2 D5(74), 34+2 F5(77), 36+3 A#5(82), 39+1 G#5(80), 40+4 G5(79), 44+2 F5(77), 46+2 D5(74), " +
            "48+1 G5(79), 49+1 F5(77), 50+1 D#5(75), 51+1 D5(74), 52+2 B4(71), 54+2 D5(74), 56+8 G5(79)\n" +
            "ch1 Pulse 2 (echo, then arpeggio, then open voicing): 3+2 G4(67), 5+2 C5(72), 7+3 D#5(75), 10+1 D5(74), 11+2 C5(72), 13+2 G4(67), 15+1 D5(74), " +
            "19+2 C5(72), 21+2 D#5(75), 23+3 G#5(80), 26+1 G5(79), 27+4 D#5(75), 31+1 D5(74), " +
            "32+1 A#4(70), 33+1 D5(74), 34+1 F5(77), 35+1 A#4(70), 36+1 D5(74), 37+1 F5(77), 38+1 A#4(70), 39+1 D5(74), " +
            "40+1 F5(77), 41+1 A#4(70), 42+1 D5(74), 43+1 F5(77), 44+1 A#4(70), 45+1 D5(74), 46+1 F5(77), 47+1 D5(74), " +
            "48+4 B4(71), 52+4 D5(74), 56+8 B4(71)\n" +
            "ch2 Triangle (octave bounce bass with chromatic approaches): 0+2 C2(36), 2+2 C3(48), 4+2 C2(36), 6+2 C3(48), 8+2 C2(36), 10+2 C3(48), 12+2 G2(43), 14+2 A2(45), " +
            "16+2 G#2(44), 18+2 G#3(56), 20+2 G#2(44), 22+2 G#3(56), 24+2 G#2(44), 26+2 G#3(56), 28+2 D#3(51), 30+2 A2(45), " +
            "32+2 A#2(46), 34+2 A#3(58), 36+2 A#2(46), 38+2 A#3(58), 40+2 A#2(46), 42+2 A#3(58), 44+2 F3(53), 46+2 A2(45), " +
            "48+2 G2(43), 50+2 G3(55), 52+2 G2(43), 54+2 G3(55), 56+2 B2(47), 58+2 D3(50), 60+2 F3(53), 62+2 B2(47)\n" +
            "ch3 Noise (GM keys: 36 kick, 38 snare, 42 hat, 45 / 48 / 50 toms, 49 crash), each of bars 1-3: 0 kick (crash 49 instead on row 0 of bar 1), " +
            "2 hat, 4 snare, 6 kick, 8 kick, 10 hat, 12 snare, 14 hat, 15 kick; bar 4 fill: 48 kick, 50 hat, 52 snare, 54 kick, 56 snare, 58 snare, " +
            "60 tom 50, 61 tom 48, 62 tom 45, 63 snare.\n" +
            "Techniques shown: a motif (pickup + rising broken chord) sequenced and varied each bar, chord tones on the beats (G# on the Ab chord, " +
            "A# on the Bb chord), one peak note (A#5) at the 3/4 point, a 16th run into the dominant and a long held ending; a dotted-8th (3-row) echo " +
            "shortened where it would cross the chord change (row 15), then a 1-row arpeggio standing in for the Bb chord, then open voicing " +
            "(B4 / D5 under G5) for the G chord; octave-bounce bass in octave 2 with chromatic approaches (A2 to G#2, A2 to A#2) and the leading tone " +
            "B2 back to C; a push kick on row 6 and a 16th pickup kick on row 15; an accelerating tom fill that hands the loop back to the crash on bar 1.\n" +
            "This example only shows the style and the note format; never copy it, write for the song in the context.\n";
    }
}
