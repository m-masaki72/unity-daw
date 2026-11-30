using System;
using System.Collections.Generic;
using UnityEngine;

namespace UniDAW
{
    /// <summary>チャンネルの種類（値は追記のみ）。VrcPulse・Saw は VRC6、Wave は GB の波形メモリと N163。</summary>
    public enum ChannelKind { Pulse, Triangle, Noise, Dpcm, Wave, VrcPulse, Saw }

    /// <summary>
    /// 曲データ。トラッカー形式（行×チャンネル×列）で保持し、
    /// ステップ表示とトラッカー表示は同じデータを編集する。
    /// </summary>
    [CreateAssetMenu(menuName = "UniDAW/Song", fileName = "NewSong")]
    public partial class Song : ScriptableObject
    {

        // 既定インストゥルメントの添字（MIDI インポートやドラムマップが使う）
        public const int InstLead = 0, InstSoft = 1, InstBass = 2, InstKick = 3, InstSnare = 4, InstHat = 5, InstCrash = 6, InstArp = 7;

        /// <summary>
        /// 今のコードが書き出すデータの版。項目の意味を変えたら上げて、<see cref="Upgrade"/> に変換を足す。
        /// 版を持たない古いアセットは 0 として読み込まれ、Validate で今の版へ上がる。
        /// </summary>
        public const int CurrentFormat = 1;
        /// <summary>このデータの版（0 = 版番号を持つ前のデータ）。</summary>
        public int formatVersion;

        /// <summary>今のコードより新しい版で保存された曲か（読めない項目があるかもしれないので編集させない）。</summary>
        public bool IsNewerFormat => formatVersion > CurrentFormat;

        public string title = "Untitled";
        /// <summary>作者名（NSF・FamiTracker の AUTHOR、動画のクレジットに使う）。</summary>
        public string artist = "";
        [Range(20, 400)] public float bpm = 150f;
        [Range(1, 16)] public int rowsPerBeat = 4;
        /// <summary>1 拍の行数（1 以上）。</summary>
        public int BeatRows => Math.Max(1, rowsPerBeat);
        /// <summary>1 小節（4 拍）の行数。</summary>
        public int BarRows => BeatRows * 4;
        [Range(1, 31)] public int speed = 6;
        public List<Instrument> instruments = new List<Instrument>();
        public List<Pattern> patterns = new List<Pattern>();
        public List<int> order = new List<int>();
        /// <summary>順序表の各エントリのトランスポーズ（半音、order と同じ長さ。ノイズには効かない）。LSDj のチェイン移調に相当。</summary>
        public List<int> orderTranspose = new List<int>();
        /// <summary>順序表の各エントリの ID（order と同じ長さ・曲の中で一意）。並べ替えや Undo を挟んでも同じエントリを指すために使う。</summary>
        public List<int> orderIds = new List<int>();
        /// <summary>チャンネルごとのミキサー設定（Channels 個）。</summary>
        public List<ChannelMix> mixer = new List<ChannelMix>();
        /// <summary>チャンネルごとの役割（Channels 個。Auto は <see cref="AutoRole"/> で決まる）。</summary>
        public List<TrackRole> roles = new List<TrackRole>();
        /// <summary>マスター音量（dB）。</summary>
        public float masterDb;
        /// <summary>センドエフェクト（ディレイ・リバーブ）。</summary>
        public SongEffects effects = new SongEffects();
        /// <summary>マスターチェーン（EQ・コンプ・リミッターなど）。</summary>
        public SongMaster master = new SongMaster();
        /// <summary>キーの主音（0..11）とスケール。Chromatic = 指定なし（補正・色分けをしない）。</summary>
        public int keyRoot;
        public ScaleMode scaleMode;
        /// <summary>FC 実機準拠：音程を 11 ビットの周期レジスタに、音量を 4 ビットに丸め、DAC の非線形を掛ける。</summary>
        public bool hardwareAccurate;

        public Scale Key => new Scale(keyRoot, scaleMode);

        public static Song CreateDefault(int patternLength = 16)
        {
            var s = CreateInstance<Song>();
            s.InitDefault(patternLength);
            return s;
        }

        public void InitDefault(int patternLength = 16)
        {
            formatVersion = CurrentFormat;
            instruments = DefaultInstruments();
            patterns = new List<Pattern> { new Pattern(patternLength, "A") };
            order = new List<int> { 0 };
            orderTranspose = new List<int> { 0 };
            mixer = DefaultMixer();
            roles = new List<TrackRole>();
            masterDb = 0f;
            effects = new SongEffects();
            master = new SongMaster();
        }

        public static List<ChannelMix> DefaultMixer()
        {
            var list = new List<ChannelMix>();
            for (int c = 0; c < BaseChannels; c++) list.Add(new ChannelMix());
            return list;
        }

        /// <summary>チャンネルのミキサー設定（範囲外・未初期化なら null。オーディオスレッドからも読む）。</summary>
        public ChannelMix Mix(int ch)
        {
            var m = mixer;
            return m != null && ch >= 0 && ch < m.Count ? m[ch] : null;
        }

        public static List<Instrument> DefaultInstruments() => new List<Instrument>
        {
            new Instrument("Lead", "15 14 13 12 | 11", "", "2"),
            new Instrument("Soft", "9 10 11 | 10 / 6 3 1 0", "", "1"),
            new Instrument("Bass", "15", "", ""),
            new Instrument("Kick", "15 13 10 7 4 2 0", "0 -2 -4 -6 -8", "0"),
            new Instrument("Snare", "15 13 11 9 8 6 5 4 3 2 1 0", "", "0"),
            new Instrument("Hat", "9 6 3 1 0", "", "0"),
            new Instrument("Crash", "13 12 12 11 11 10 10 9 9 8 8 7 7 6 6 5 5 4 4 3 3 2 2 1 1 0", "", "0"),
            new Instrument("Arp", "13 12 11 | 10 / 6 3 0", "| 0 0 4 4 7 7", "0"),
        };

        public Instrument GetInstrument(int index) =>
            index >= 0 && index < instruments.Count ? instruments[index] : null;

        public Pattern GetPattern(int index) =>
            index >= 0 && index < patterns.Count ? patterns[index] : null;

        public int PatternAtOrder(int orderIndex) =>
            orderIndex >= 0 && orderIndex < order.Count ? order[orderIndex] : -1;

        public const int MaxTranspose = 48;

        public int TransposeAtOrder(int orderIndex) =>
            orderTranspose != null && orderIndex >= 0 && orderIndex < orderTranspose.Count ? orderTranspose[orderIndex] : 0;

        /// <summary>順序表にエントリを挿入（トランスポーズも同期）。</summary>
        public void InsertOrder(int index, int pattern, int transpose = 0)
        {
            SyncOrderTranspose();
            index = Math.Max(0, Math.Min(order.Count, index));
            order.Insert(index, pattern);
            orderTranspose.Insert(index, transpose);
            orderIds.Insert(index, NewOrderId());
        }

        public void RemoveOrder(int index)
        {
            SyncOrderTranspose();
            if (index < 0 || index >= order.Count) return;
            order.RemoveAt(index);
            orderTranspose.RemoveAt(index);
            orderIds.RemoveAt(index);
        }

        public void SetOrderTranspose(int index, int transpose)
        {
            SyncOrderTranspose();
            if (index < 0 || index >= order.Count) return;
            orderTranspose[index] = Math.Max(-MaxTranspose, Math.Min(MaxTranspose, transpose));
        }

        public void SwapOrder(int a, int b)
        {
            SyncOrderTranspose();
            (order[a], order[b]) = (order[b], order[a]);
            (orderTranspose[a], orderTranspose[b]) = (orderTranspose[b], orderTranspose[a]);
            (orderIds[a], orderIds[b]) = (orderIds[b], orderIds[a]);
        }

        /// <summary>エントリ <paramref name="index"/> の ID（範囲外なら -1）。</summary>
        public int OrderId(int index)
        {
            SyncOrderTranspose();
            return index >= 0 && index < orderIds.Count ? orderIds[index] : -1;
        }

        /// <summary>ID が <paramref name="id"/> のエントリの位置（無ければ -1）。</summary>
        public int OrderIndexOfId(int id)
        {
            if (id < 0) return -1;
            SyncOrderTranspose();
            return orderIds.IndexOf(id);
        }

        int NewOrderId()
        {
            int max = 0;
            foreach (var id in orderIds) if (id > max) max = id;
            return max + 1;
        }

        /// <summary>トランスポーズ表と ID 列を順序表と同じ長さに揃える（order を直接編集するインポート等に備える）。ID の重複・欠けは振り直す。</summary>
        void SyncOrderTranspose()
        {
            if (order == null) order = new List<int>();
            if (orderTranspose == null) orderTranspose = new List<int>();
            while (orderTranspose.Count < order.Count) orderTranspose.Add(0);
            if (orderTranspose.Count > order.Count) orderTranspose.RemoveRange(order.Count, orderTranspose.Count - order.Count);
            if (orderIds == null) orderIds = new List<int>();
            if (orderIds.Count > order.Count) orderIds.RemoveRange(order.Count, orderIds.Count - order.Count);
            HashSet<int> seen = null;
            for (int i = 0; i < orderIds.Count; i++)
            {
                if (orderIds[i] > 0 && (seen ??= new HashSet<int>()).Add(orderIds[i])) continue;
                orderIds[i] = -1;
            }
            for (int i = 0; i < orderIds.Count; i++)
                if (orderIds[i] < 0) orderIds[i] = NewOrderId();
            while (orderIds.Count < order.Count) orderIds.Add(NewOrderId());
        }

        /// <summary>シリアライズ後やインポート後に形を整える。</summary>
        public void Validate()
        {
            if (formatVersion < CurrentFormat) Upgrade();
            if (instruments == null) instruments = new List<Instrument>();
            foreach (var inst in instruments) inst?.EnsureShape();
            if (mixer == null) mixer = new List<ChannelMix>();
            while (mixer.Count < Channels) mixer.Add(new ChannelMix());
            if (mixer.Count > Channels) mixer.RemoveRange(Channels, mixer.Count - Channels);
            for (int c = 0; c < mixer.Count; c++)
            {
                if (mixer[c] == null) mixer[c] = new ChannelMix();
                mixer[c].volumeDb = ChannelMix.ClampDb(mixer[c].volumeDb);
                mixer[c].pan = ChannelMix.ClampPan(mixer[c].pan);
                mixer[c].SetSend(SendKind.Delay, mixer[c].delaySend);
                mixer[c].SetSend(SendKind.Reverb, mixer[c].reverbSend);
                foreach (MixParam p in Enum.GetValues(typeof(MixParam))) mixer[c].Set(p, mixer[c].Get(p));
            }
            if (roles == null) roles = new List<TrackRole>();
            while (roles.Count < Channels) roles.Add(TrackRole.Auto);
            if (roles.Count > Channels) roles.RemoveRange(Channels, roles.Count - Channels);
            for (int c = 0; c < roles.Count; c++)
                if ((int)roles[c] < 0 || (int)roles[c] >= TrackRoles.Count) roles[c] = TrackRole.Auto;
            if (samples == null) samples = new List<DpcmSample>();
            samples.RemoveAll(x => x == null);
            foreach (var smp in samples) if (smp.data == null) smp.data = Array.Empty<byte>();
            n163Channels = Math.Max(1, Math.Min(MaxN163Channels, n163Channels));
            if (effects == null) effects = new SongEffects();
            effects.Validate();
            effects.sidechainSource = Math.Min(Channels - 1, effects.sidechainSource);
            if (master == null) master = new SongMaster();
            master.Validate();
            masterDb = ChannelMix.ClampDb(masterDb);
            var key = Key;
            keyRoot = key.root;
            scaleMode = key.mode;
            if (patterns == null) patterns = new List<Pattern>();
            if (order == null) order = new List<int>();
            if (patterns.Count == 0) patterns.Add(new Pattern(16, "A", Channels));
            foreach (var p in patterns) p.EnsureShape(Channels);
            for (int i = 0; i < order.Count; i++)
                order[i] = Math.Max(0, Math.Min(patterns.Count - 1, order[i]));
            if (order.Count == 0) order.Add(0);
            SyncOrderTranspose();
            for (int i = 0; i < orderTranspose.Count; i++)
                orderTranspose[i] = Math.Max(-MaxTranspose, Math.Min(MaxTranspose, orderTranspose[i]));
        }

        /// <summary>古い版のデータを今の版へ上げる（版ごとの変換をここに順に足す）。</summary>
        void Upgrade()
        {
            // 例：if (formatVersion < 2) { /* 1 → 2 の変換 */ }
            // 0 → 1：版番号の導入のみ（中身は同じ）
            formatVersion = CurrentFormat;
        }

        void OnValidate() => Validate();
    }
}
