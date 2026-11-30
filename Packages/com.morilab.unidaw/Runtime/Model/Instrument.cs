using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UniDAW
{
    /// <summary>
    /// FamiTracker 風のマクロ列。ティック毎に1つ進む。
    /// テキスト表記: "15 14 | 12 11 / 8 4 0"  ("|" の次がループ開始, "/" の次がリリース開始)
    /// </summary>
    [Serializable]
    public class Sequence
    {
        public int[] values = Array.Empty<int>();
        public int loop = -1;
        public int release = -1;

        public bool IsEmpty => values == null || values.Length == 0;

        public static Sequence Parse(string text)
        {
            var seq = new Sequence();
            if (string.IsNullOrWhiteSpace(text)) return seq;
            var list = new List<int>();
            var tokens = text.Replace("|", " | ").Replace("/", " / ")
                .Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var tok in tokens)
            {
                if (tok == "|") { seq.loop = list.Count; continue; }
                if (tok == "/") { seq.release = list.Count; continue; }
                if (int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) list.Add(v);
            }
            seq.values = list.ToArray();
            if (seq.loop >= seq.values.Length) seq.loop = -1;
            if (seq.release >= seq.values.Length) seq.release = -1;
            return seq;
        }

        public override string ToString()
        {
            if (IsEmpty) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i == loop) sb.Append("| ");
                if (i == release) sb.Append("/ ");
                sb.Append(values[i].ToString(CultureInfo.InvariantCulture));
                if (i < values.Length - 1) sb.Append(' ');
            }
            return sb.ToString();
        }

        public Sequence Clone() => new Sequence { values = (int[])values.Clone(), loop = loop, release = release };

        /// <summary>現在値を返し pos を進める。released 前はリリース位置より手前でループ／ホールド。</summary>
        public int Step(ref int pos, bool released)
        {
            int len = values.Length;
            if (pos >= len) pos = len - 1;
            if (pos < 0) pos = 0;
            int v = values[pos];
            int next = pos + 1;
            if (!released)
            {
                int end = release > 0 ? release : len;
                if (next >= end)
                    next = loop >= 0 && loop < end ? loop : end - 1;
            }
            else if (next >= len)
            {
                // リリース後：ループ点がリリース部にある（またはリリース指定なし）ならループ、それ以外は最後の値で保持
                next = loop >= 0 && loop < len && (release <= 0 || loop >= release) ? loop : len - 1;
            }
            pos = next;
            return v;
        }
    }

    /// <summary>楽器のマクロの種類（int としてシリアライズされるので値は固定）。</summary>
    public enum MacroKind { Volume = 0, Arpeggio = 1, Pitch = 2, Duty = 3 }

    /// <summary>
    /// 楽器が鳴らす波形の種類。Track はチャンネルの種類に従う（既定）。
    /// 音程のあるチャンネルでだけ効き、ノイズ・DPCM では無視する。値は保存されるので末尾に追記する。
    /// </summary>
    public enum InstrumentVoice { Track = 0, Pulse, VrcPulse, Triangle, Saw, Wave }

    public static class InstrumentVoices
    {
        public static string[] Names => new[]
        {
            Loc.T("トラックに従う", "Follow track"), Loc.T("矩形波", "Pulse"), Loc.T("矩形波 VRC6", "Pulse VRC6"),
            Loc.T("三角波", "Triangle"), Loc.T("ノコギリ波", "Sawtooth"), Loc.T("波形メモリ", "Wavetable"),
        };

        public static string Name(InstrumentVoice v)
        {
            var n = Names;
            int i = (int)v;
            return i >= 0 && i < n.Length ? n[i] : n[0];
        }

        /// <summary>チャンネルの種類に直す（Track は null）。</summary>
        public static ChannelKind? ToKind(this InstrumentVoice v)
        {
            switch (v)
            {
                case InstrumentVoice.Pulse: return ChannelKind.Pulse;
                case InstrumentVoice.VrcPulse: return ChannelKind.VrcPulse;
                case InstrumentVoice.Triangle: return ChannelKind.Triangle;
                case InstrumentVoice.Saw: return ChannelKind.Saw;
                case InstrumentVoice.Wave: return ChannelKind.Wave;
                default: return null;
            }
        }
    }

    [Serializable]
    public class Instrument
    {
        public string name = "Instrument";
        /// <summary>0..15</summary>
        public Sequence volume = new Sequence();
        /// <summary>半音オフセット</summary>
        public Sequence arpeggio = new Sequence();
        /// <summary>0..3（ノイズは bit0 でショートモード）</summary>
        public Sequence duty = new Sequence();
        /// <summary>音程の微調整（1/16 半音、tick ごとに積み上がる相対値。FamiTracker の Pitch マクロ相当）。</summary>
        public Sequence pitch = new Sequence();
        /// <summary>波形メモリ（GB の Wave・N163）の 1 周期 <see cref="WaveLength"/> 段、各 0-15。空なら <see cref="DefaultWave"/>。</summary>
        public int[] wave = Array.Empty<int>();
        /// <summary>鳴らす波形の種類（Track ならチャンネルに従う）。<see cref="Song.VoiceKind"/> で決まる。</summary>
        public InstrumentVoice voice;
        /// <summary>表示の色（0 なら波形の種類で自動。決めたときは 0xRRGGBB に <see cref="ColorSet"/> を立てる）。</summary>
        public int color;

        public const int ColorSet = 0x1000000;

        public const int WaveLength = 32;
        /// <summary>波形を描いていない楽器の波形（4 ビットのサイン波）。</summary>
        public static readonly int[] DefaultWave = MakeSine();

        static int[] MakeSine()
        {
            var w = new int[WaveLength];
            for (int i = 0; i < w.Length; i++) w[i] = (int)Math.Round(7.5 + 7.5 * Math.Sin(2 * Math.PI * i / WaveLength));
            return w;
        }

        /// <summary>鳴らす波形（未設定・長さ違いは既定の波形）。</summary>
        public int[] WaveOrDefault => wave != null && wave.Length == WaveLength ? wave : DefaultWave;

        static readonly int[] SquareWave = WavePreset(3), TriangleWave = WavePreset(1), SawWave = WavePreset(2);

        /// <summary>
        /// 波形メモリで鳴らす波形。描いた波形があればそれ、無ければ楽器の波形の種類の形（矩形・三角・ノコギリ）、
        /// それも無ければ既定のサイン波。実機準拠の曲で、波形メモリのチャンネルが楽器の種類の音を真似るのに使う。
        /// </summary>
        public int[] PlayWave
        {
            get
            {
                if (wave != null && wave.Length == WaveLength) return wave;
                switch (voice)
                {
                    case InstrumentVoice.Pulse:
                    case InstrumentVoice.VrcPulse: return SquareWave;
                    case InstrumentVoice.Triangle: return TriangleWave;
                    case InstrumentVoice.Saw: return SawWave;
                    default: return DefaultWave;
                }
            }
        }

        /// <summary>波形のひな形の名前（<see cref="WavePreset"/> の番号順）。</summary>
        public static readonly string[] WavePresetNames = { "Sine", "Triangle", "Saw", "Square", "Pulse 25%" };

        /// <summary>波形のひな形（各 0-15、長さ <see cref="WaveLength"/>）。</summary>
        public static int[] WavePreset(int kind)
        {
            var w = new int[WaveLength];
            for (int i = 0; i < WaveLength; i++)
            {
                double t = i / (double)WaveLength;
                double v;
                switch (kind)
                {
                    case 1: v = t < 0.5 ? t * 2 : 2 - t * 2; break;
                    case 2: v = t; break;
                    case 3: v = t < 0.5 ? 1 : 0; break;
                    case 4: v = t < 0.25 ? 1 : 0; break;
                    default: return (int[])DefaultWave.Clone();
                }
                w[i] = Math.Max(0, Math.Min(15, (int)Math.Round(v * 15)));
            }
            return w;
        }

        /// <summary>波形を 16 進 32 文字で書く（GB の波形 RAM と同じ並び）。</summary>
        public static string WaveToText(int[] w)
        {
            var sb = new System.Text.StringBuilder(WaveLength);
            foreach (int v in w ?? DefaultWave) sb.Append("0123456789ABCDEF"[Math.Max(0, Math.Min(15, v))]);
            return sb.ToString();
        }

        /// <summary>16 進の文字列を波形にする（空白は無視、ちょうど 32 桁のときだけ成功）。</summary>
        public static bool TryParseWave(string text, out int[] w)
        {
            w = null;
            if (text == null) return false;
            var a = new System.Collections.Generic.List<int>(WaveLength);
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c)) continue;
                int v = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                if (v < 0) return false;
                a.Add(v);
            }
            if (a.Count != WaveLength) return false;
            w = a.ToArray();
            return true;
        }

        /// <summary>長さ違いの列を波形にする（足りない分は最後の値で埋め、余りは捨て、0-15 に収める）。</summary>
        public static int[] FitWave(int[] values)
        {
            var w = new int[WaveLength];
            int n = values?.Length ?? 0;
            for (int i = 0; i < WaveLength; i++)
                w[i] = n == 0 ? DefaultWave[i] : Math.Max(0, Math.Min(15, values[Math.Min(i, n - 1)]));
            return w;
        }

        public Instrument() { }

        public Instrument(string name, string vol, string arp = "", string duty = "", string pitch = "")
        {
            this.name = name;
            volume = Sequence.Parse(vol);
            arpeggio = Sequence.Parse(arp);
            this.duty = Sequence.Parse(duty);
            this.pitch = Sequence.Parse(pitch);
        }

        public Instrument Clone() => new Instrument
        {
            name = name, volume = volume.Clone(), arpeggio = arpeggio.Clone(), duty = duty.Clone(), pitch = pitch.Clone(), wave = (int[])(wave ?? Array.Empty<int>()).Clone(), voice = voice, color = color,
        };

        public Sequence GetMacro(MacroKind kind)
        {
            switch (kind)
            {
                case MacroKind.Volume: return volume;
                case MacroKind.Arpeggio: return arpeggio;
                case MacroKind.Pitch: return pitch;
                default: return duty;
            }
        }

        public void SetMacro(MacroKind kind, Sequence seq)
        {
            seq = seq ?? new Sequence();
            switch (kind)
            {
                case MacroKind.Volume: volume = seq; break;
                case MacroKind.Arpeggio: arpeggio = seq; break;
                case MacroKind.Pitch: pitch = seq; break;
                default: duty = seq; break;
            }
        }

        /// <summary>マクロの値の範囲（編集 UI 用。アルペジオは半音、ピッチは 1/16 半音/tick）。</summary>
        public static void MacroRange(MacroKind kind, out int min, out int max)
        {
            switch (kind)
            {
                case MacroKind.Volume: min = 0; max = 15; break;
                case MacroKind.Arpeggio: min = -24; max = 24; break;
                case MacroKind.Pitch: min = -32; max = 32; break;
                default: min = 0; max = 7; break; // FC・GB は 0-3、VRC6 は 0-7
            }
        }

        /// <summary>古いデータ（列の追加前に保存されたもの）の欠けを埋める。</summary>
        public void EnsureShape()
        {
            if (volume == null) volume = new Sequence();
            if (arpeggio == null) arpeggio = new Sequence();
            if (duty == null) duty = new Sequence();
            if (pitch == null) pitch = new Sequence();
            if (wave == null) wave = Array.Empty<int>();
            if (volume.values == null) volume.values = Array.Empty<int>();
            if (arpeggio.values == null) arpeggio.values = Array.Empty<int>();
            if (duty.values == null) duty.values = Array.Empty<int>();
            if (pitch.values == null) pitch.values = Array.Empty<int>();
        }
    }
}
