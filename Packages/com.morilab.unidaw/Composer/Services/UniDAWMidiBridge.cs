using System.Collections.Concurrent;
using UniDAW.Midi;

namespace UniDAW.Composer
{
    /// <summary>ライブ入力（MIDI/キーボード）で解決済みのノート。</summary>
    public struct LiveNote
    {
        public int channel;
        public int note;
        public int instrument;
        public int volume;
        public bool on;
    }

    /// <summary>
    /// MIDI 入力 → エンジン（ドライバスレッドから即発音）＋ メインスレッド用キュー（記録用）。
    /// </summary>
    public static class UniDAWMidiBridge
    {
        public static volatile ChipEngine Engine;
        public static volatile int TargetChannel;
        /// <summary>チャンネルごとの入力楽器（持ち主のセッションの配列）。</summary>
        public static volatile int[] Instruments = DefaultInstruments();
        /// <summary>MIDI 入力を受け取るセッション（記録するのはこのセッションだけ）。</summary>
        public static volatile object Owner;
        public static int[] DefaultInstruments() { var a = new int[Song.MaxChannels]; a[1] = Song.InstSoft; a[2] = Song.InstBass; a[3] = Song.InstSnare; for (int i = 0; i < a.Length; i++) if (i == 0 || i >= Song.BaseChannels) a[i] = Song.InstLead; return a; }
        public static readonly ConcurrentQueue<LiveNote> Pending = new ConcurrentQueue<LiveNote>();
        static readonly int[] lastRaw = NewFilled(Song.MaxChannels);
        /// <summary>押されている生ノート番号ごとの発音チャンネル（押下中にチャンネルを移っても正しく離すため）。</summary>
        static readonly int[] heldChannel = NewHeld();
        static int[] NewFilled(int n) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = -1; return a; }
        static int[] NewHeld() { var a = new int[128]; for (int i = 0; i < a.Length; i++) a[i] = -1; return a; }

        static UniDAWMidiBridge() => MidiInput.Received += OnMidi;

        /// <summary>MIDI 入力の受け取りを始める（何度呼んでもよい）。デバイスを閉じるのはホストの役目。</summary>
        public static void Init() { }

        /// <summary>MIDI メッセージを処理する（デバイス入力のほか、仮想鍵盤やテストからも呼べる）。</summary>
        public static void OnMidi(MidiMessage m)
        {
            if (!m.IsNoteOn && !m.IsNoteOff) return;
            bool drum = m.Channel == 9;
            int ch = drum ? 3 : TargetChannel;
            int raw = m.data1 & 127;
            if (m.IsNoteOff && !drum && heldChannel[raw] >= 0) ch = heldChannel[raw];
            if (ch < 0 || ch >= Song.MaxChannels) return;
            int note = m.data1;
            int inst = Instruments[ch];
            if (ch == 3)
            {
                if (drum)
                {
                    var hit = DrumMap.Map(note);
                    note = hit.pitch;
                    inst = hit.instrument;
                }
                else note %= 16;
            }
            else
            {
                note = System.Math.Max(NoteText.MinNote, System.Math.Min(NoteText.MaxNote, note));
            }

            var e = Engine;
            if (m.IsNoteOn)
            {
                int vol = System.Math.Max(1, System.Math.Min(15, (int)System.Math.Round(m.data2 / 127.0 * 15)));
                lastRaw[ch] = m.data1;
                if (!drum) heldChannel[raw] = ch;
                e?.NoteOn(ch, note, vol, inst);
                Pending.Enqueue(new LiveNote { channel = ch, note = note, instrument = inst, volume = vol, on = true });
            }
            else
            {
                if (!drum) heldChannel[raw] = -1;
                if (!drum && lastRaw[ch] == m.data1)
                {
                    e?.NoteOff(ch);
                    lastRaw[ch] = -1;
                }
                Pending.Enqueue(new LiveNote { channel = ch, note = note, on = false });
            }
        }
    }
}
