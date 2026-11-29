namespace UniDAW.Composer
{
    /// <summary>
    /// どの依頼にも先頭に付ける共通の知識（チップチューンの作法集とお手本のパターン）。
    /// 文面は固定なので、API ではキャッシュの区切りを付けて 2 回目から安く読ませる（依頼の種類をまたいでも共有される）。
    /// </summary>
    public static class ClaudeKnowledge
    {
        public const string Text =
            "# Chiptune craft reference (shared by every UniDAW request)\n\n" +
            "## Writing for few monophonic channels\n" +
            "- Implied harmony: with only one or two melodic voices, outline the chord with the bass root and let the lead land on chord tones " +
            "(3rd / 5th / 7th) on strong beats; passing and neighbour tones go on weak rows.\n" +
            "- Fast arpeggio: 1-row notes cycling through chord tones (root-3rd-5th) on one channel sound like a full chord. " +
            "Use it on the harmony channel for pads, or briefly on the lead to fill a held note.\n" +
            "- Echo channel: copy the lead onto a second pulse channel delayed by 2-3 rows (quieter instrument) for a free delay / stereo width. " +
            "Cut the echo when it would clash with the next chord.\n" +
            "- Octave bounce bass: alternate root and the octave above in 8th notes (2 rows at 4 rows per beat); approach the next chord root " +
            "by a chromatic or scale step on the last 8th of the bar.\n" +
            "- Pedal and ostinato: a repeating 1-2 bar bass or arpeggio figure under changing melody builds tension (good for battle / dungeon).\n" +
            "- Call and response: the harmony answers the lead's phrase ends instead of moving at the same time; leave rests so each voice breathes.\n" +
            "- Pickup notes: start phrases one or two 8ths before the bar line to drive forward; end phrases on a long note.\n" +
            "- Phrase in 2 + 2 bars (question / answer) or 4 + 4; repeat a motif with a variation the second time (raise the peak, change the ending).\n" +
            "- Register: lead around C4-C6, harmony below the lead, triangle bass E1-G3 (MIDI 28-55).\n" +
            "- Loops: the last bar should lead back to the first (dominant or leading tone into the tonic, or a drum fill).\n\n" +
            "## Drums on noise (and DPCM)\n" +
            "- Backbeat: kick on beats 1 and 3 (plus syncopated kicks on the and of 2 / 4 for drive), snare on 2 and 4, hats on the off-beats. " +
            "One hit per row: a crash replaces the kick on that row.\n" +
            "- Fills in the last bar of a phrase: snare / tom runs that speed up (8ths then 16ths), a crash on the next downbeat.\n" +
            "- Half-time feel (snare only on beat 3) for heavy or slow sections; double-time hats for energy.\n" +
            "- DPCM carries sampled kick / snare / bass hits; noise then plays only hats and texture.\n\n" +
            "## Instrument (macro) techniques\n" +
            "- Volume envelopes: plucky lead \"15 12 10 9 | 8\", soft pad \"4 7 10 | 10 / 6 3 0\", echo instrument = the lead envelope at half volume.\n" +
            "- Duty movement: a lead that starts at 2 (50%) and settles on 1 (25%) sounds brighter on the attack; cycling duty 0 1 2 1 gives a phasing sweep.\n" +
            "- Arpeggio macros: \"| 0 4 7\" (major) or \"| 0 3 7\" (minor) loop a chord on one note; \"12 0\" adds an octave blip on the attack.\n" +
            "- Pitch macros: delayed vibrato (a few zeros, then a loop of -1 1 1 -1); a fast run of negatives for a drop.\n" +
            "- Kick on triangle or noise: a quick downward pitch / arpeggio drop (arpeggio \"12 6 0\" or pitch \"-8 -8 -8\") with a short volume.\n" +
            "- Hi-hat: noise with a 2-3 tick volume (\"10 4 0\"); open hat longer (\"10 8 6 4 2 0\"); duty 1 (short mode) for metallic hits.\n" +
            "- VRC6: duty 0-7 gives eight widths (7 = square); the sawtooth makes a fat bass or brass-like lead. " +
            "N163 / Game Boy Wave: the instrument's 32-step wave sets the timbre (sine-ish for flutes and bass, stepped for organs).\n\n" +
            "## Mixing chiptune\n" +
            "- Keep the lead centred and loudest; pan the two pulses slightly apart (about +-0.2-0.3) when they play different parts, less when one echoes the other.\n" +
            "- Triangle has no volume control: balance it with its fader and keep it centred. Duck pads and harmony gently from the kick.\n\n" +
            "## Example pattern (format reference; C minor, 120 BPM, 4 rows per beat, 64 rows = 4 bars)\n" +
            "Chords: Cm @0, G# @16, A# @32, G @48 (Cm Ab Bb G).\n" +
            "ch0 Pulse 1 (lead): 0+2 G4(67), 2+2 C5(72), 4+3 D#5(75), 7+1 D5(74), 8+2 C5(72), 10+2 G4(67), 12+4 D5(74), " +
            "16+2 C5(72), 18+2 D#5(75), 20+3 G5(79), 23+1 F5(77), 24+4 D#5(75), 28+2 D5(74), 30+2 C5(72), " +
            "32+2 D5(74), 34+2 F5(77), 36+3 A#5(82), 39+1 G#5(80), 40+4 G5(79), 44+2 F5(77), 46+2 D5(74), " +
            "48+1 G5(79), 49+1 F5(77), 50+1 D#5(75), 51+1 D5(74), 52+2 B4(71), 54+2 D5(74), 56+8 G5(79)\n" +
            "ch1 Pulse 2 (echo, then arpeggio, then thirds): 3+2 G4(67), 5+2 C5(72), 7+3 D#5(75), 10+1 D5(74), 11+2 C5(72), 13+2 G4(67), 15+4 D5(74), " +
            "19+2 C5(72), 21+2 D#5(75), 23+3 G5(79), 26+1 F5(77), 27+4 D#5(75), 31+1 D5(74), " +
            "32+1 A#4(70), 33+1 D5(74), 34+1 F5(77), 35+1 A#4(70), 36+1 D5(74), 37+1 F5(77), 38+1 A#4(70), 39+1 D5(74), " +
            "40+1 F5(77), 41+1 A#4(70), 42+1 D5(74), 43+1 F5(77), 44+1 A#4(70), 45+1 D5(74), 46+1 F5(77), 47+1 D5(74), " +
            "48+4 B4(71), 52+4 D5(74), 56+8 B4(71)\n" +
            "ch2 Triangle (octave bounce bass with chromatic approaches): 0+2 C2(36), 2+2 C3(48), 4+2 C2(36), 6+2 C3(48), 8+2 C2(36), 10+2 C3(48), 12+2 G2(43), 14+2 A2(45), " +
            "16+2 G#1(32), 18+2 G#2(44), 20+2 G#1(32), 22+2 G#2(44), 24+2 G#1(32), 26+2 G#2(44), 28+2 D#2(39), 30+2 A1(33), " +
            "32+2 A#1(34), 34+2 A#2(46), 36+2 A#1(34), 38+2 A#2(46), 40+2 A#1(34), 42+2 A#2(46), 44+2 F2(41), 46+2 A1(33), " +
            "48+2 G1(31), 50+2 G2(43), 52+2 G1(31), 54+2 G2(43), 56+2 B1(35), 58+2 D2(38), 60+2 F2(41), 62+2 B1(35)\n" +
            "ch3 Noise (GM keys: 36 kick, 38 snare, 42 hat, 45 / 48 / 50 toms, 49 crash), each bar of bars 1-3: 0 kick (crash 49 on row 0 of bar 1), 2 hat, 4 snare, 6 kick, " +
            "8 kick, 10 hat, 12 snare, 14 hat, 15 kick; bar 4 fill: 48 kick, 50 hat, 52 snare, 54 kick, 56 snare, 58 snare, 60 tom 50, 61 tom 48, 62 tom 45, 63 snare.\n" +
            "Techniques shown: pickup into each phrase, chord tones on the beats, a fast descending run into the dominant, a long held note at the end, " +
            "a 3-row echo that drops out before the arpeggio, a 1-row arpeggio standing in for the Bb chord, thirds under the final G, " +
            "octave-bounce bass with chromatic approach notes (A2 to Ab, A1 to Bb, A1 to G) and the leading tone B1 back to C, " +
            "a syncopated kick on the and of 4, and a speeding-up tom fill that hands the loop back to the crash on bar 1.\n" +
            "This example only shows the style and the note format; never copy it, write for the song in the context.\n";
    }
}
