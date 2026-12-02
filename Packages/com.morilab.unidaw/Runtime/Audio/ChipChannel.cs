using System;

namespace UniDAW
{
    /// <summary>
    /// 1 チャンネル分の発音処理：インストゥルメントのシーケンス・ノート単位のエフェクト・音源ボイス。
    /// シーケンサー（行・tick の進行）とは独立しており、<see cref="ChipEngine"/> から tick ごとに駆動される。
    /// オーディオスレッドで動くので、生成後はアロケーションしない。
    /// </summary>
    internal sealed class ChipChannel
    {
        ChipVoice voice;

        bool active;
        bool released;
        int baseNote;
        float pitch;
        float volume;
        int volPos, arpPos, dutyPos, pitchPos;
        /// <summary>ピッチマクロが最後まで進んで止まった（相対値なので、ループが無ければ最後の値を足し続けない）。</summary>
        bool pitchDone;
        float pitchMacro;
        int arpX, arpY, arpStep;
        int slide;
        /// <summary>スイープで 1 tick に動く音程（半音、上が正）。</summary>
        float sweep;
        int portaSpeed;
        float portaTarget = -1;
        int vibSpeed, vibDepth;
        float vibPhase;
        int volSlide;
        int dutyOverride = -1;
        int cutTick = -1;

        /// <summary>使用中のインストゥルメント番号（-1 = 未設定）。</summary>
        public int Instrument = -1;

        public ChipChannel(ChannelKind kind) => voice = ChipVoice.Create(kind);

        public ChannelKind Kind => voice.kind;

        /// <summary>曲の音源構成が変わったら種類を替える（鳴っている音は止める）。</summary>
        public void SetKind(ChannelKind kind)
        {
            if (voice.kind == kind) return;
            voice = ChipVoice.Create(kind);
            Cut();
        }

        /// <summary>DPCM のサンプルを頭から鳴らす（<see cref="Trigger"/> の後に呼ぶ。null なら黙る）。</summary>
        public void StartSample(DpcmSample s)
        {
            if (s == null || s.data.Length == 0) { Cut(); return; }
            voice.StartSample(s.data, Dpcm.RateHz(s.rate), s.loop);
            HwSample = s;
            HwSampleStarts++;
        }

        /// <summary>鳴らしている DPCM サンプル（NSF 書き出し用）。</summary>
        public DpcmSample HwSample { get; private set; }
        /// <summary>DPCM を鳴らし始めた回数（NSF 書き出しで鳴らし直しを見分ける）。</summary>
        public int HwSampleStarts { get; private set; }

        public bool Active => active;
        /// <summary>鳴っていてリリース前か（ポルタメントで音程だけ変えられる状態）。</summary>
        public bool Sustaining => active && !released;
        /// <summary>現在の音量（0-15）。</summary>
        public float Volume => volume;
        /// <summary>最終ピッチ（半音、小数あり）。</summary>
        public float OutPitch { get; private set; }

        // ---- 実機（2A03）のレジスタに書く値。モードによらず毎 tick 更新する（NSF 書き出し・注意表示用）
        /// <summary>4 ビット音量（鳴っていなければ 0）。</summary>
        public int HwVolume { get; private set; }
        /// <summary>矩形波のデューティ（0-3）。</summary>
        public int HwDuty { get; private set; }
        /// <summary>矩形波・三角波は 11 ビットの周期、ノイズは周期番号（0 = 最も高い）。</summary>
        public int HwPeriod { get; private set; }
        /// <summary>ノイズの短周期モード。</summary>
        public bool HwShort { get; private set; }

        public float NextSample(double sampleRate) => voice.Next(sampleRate);

        /// <summary>即座に無音にする。</summary>
        public void Cut()
        {
            active = false;
            voice.gate = false;
            HwVolume = 0;
        }

        public void SetVolume(int v) => volume = v;

        /// <summary>新しいノートを発音する（ノート単位のエフェクトはリセット）。</summary>
        public void Trigger(int note, int vol)
        {
            active = true;
            released = false;
            baseNote = note;
            pitch = note;
            volume = Math.Max(0, Math.Min(15, vol));
            volPos = arpPos = dutyPos = pitchPos = 0;
            pitchMacro = 0;
            pitchDone = false;
            arpX = arpY = arpStep = 0;
            slide = 0;
            sweep = 0;
            portaSpeed = 0;
            portaTarget = -1;
            vibSpeed = vibDepth = 0;
            vibPhase = 0;
            volSlide = 0;
            dutyOverride = -1;
            cutTick = -1;
            voice.gate = true;
            HwSample = null;
        }

        /// <summary>発音中の音を再トリガーせず、目標音程へポルタメントさせる。</summary>
        public void GlideTo(int note)
        {
            portaTarget = note;
            baseNote = note;
        }

        /// <summary>ノートオフ：リリース区間があればそこへ、なければ止める。</summary>
        public void Release(Instrument inst)
        {
            if (!active) return;
            if (inst != null && !inst.volume.IsEmpty && inst.volume.release >= 0)
            {
                released = true;
                volPos = inst.volume.release;
                if (inst.arpeggio.release >= 0) arpPos = inst.arpeggio.release;
                if (inst.duty.release >= 0) dutyPos = inst.duty.release;
                if (inst.pitch != null && inst.pitch.release >= 0) { pitchPos = inst.pitch.release; pitchDone = false; }
            }
            else Cut();
        }

        /// <summary>チャンネル単位のエフェクトを適用する（Speed などシーケンサー側の効果は扱わない）。</summary>
        public void ApplyFx(Fx fx)
        {
            switch (fx.type)
            {
                case FxType.Arpeggio:
                    arpX = fx.X;
                    arpY = fx.Y;
                    arpStep = 0;
                    break;
                case FxType.SlideUp:
                    slide = fx.param;
                    break;
                case FxType.SlideDown:
                    slide = -fx.param;
                    break;
                case FxType.Portamento:
                    portaSpeed = fx.param;
                    break;
                case FxType.Vibrato:
                    vibSpeed = fx.X;
                    vibDepth = fx.Y;
                    break;
                case FxType.VolumeSlide:
                    volSlide = fx.X - fx.Y;
                    break;
                case FxType.Duty:
                    dutyOverride = voice.kind == ChannelKind.VrcPulse ? fx.param & 7 : fx.param & 3;
                    break;
                case FxType.NoteCut:
                    cutTick = fx.param;
                    break;
                case FxType.SweepUp:
                case FxType.SweepDown:
                    sweep = voice.kind == ChannelKind.Pulse ? NesApu.SweepPerTick(fx.X, fx.Y, fx.type == FxType.SweepUp) : 0;
                    break;
                case FxType.NoteSlideUp:
                case FxType.NoteSlideDown:
                    if (!active || fx.Y == 0) break;
                    int target = baseNote + (fx.type == FxType.NoteSlideUp ? fx.Y : -fx.Y);
                    portaTarget = Math.Max(0, Math.Min(127, target));
                    baseNote = (int)portaTarget;
                    portaSpeed = fx.X * 2 + 1;
                    break;
            }
        }

        /// <summary>
        /// 1 tick 進めてボイスのパラメータを更新する。
        /// <paramref name="rowTick"/> は行内の tick 位置（再生停止中は -1、ノートカット判定に使う）。
        /// </summary>
        public void Update(Instrument inst, int rowTick, bool hardware = false)
        {
            if (!active)
            {
                voice.gate = false;
                HwVolume = 0;
                return;
            }

            if (cutTick >= 0 && rowTick >= cutTick)
            {
                Cut();
                return;
            }

            int seqVol = 15, seqArp = 0, seqDuty = -1;
            if (inst != null)
            {
                if (!inst.volume.IsEmpty) seqVol = inst.volume.Step(ref volPos, released);
                if (!inst.arpeggio.IsEmpty) seqArp = inst.arpeggio.Step(ref arpPos, released);
                if (!inst.duty.IsEmpty) seqDuty = inst.duty.Step(ref dutyPos, released);
                if (inst.pitch != null && !inst.pitch.IsEmpty && !pitchDone)
                {
                    int before = pitchPos;
                    pitchMacro += inst.pitch.Step(ref pitchPos, released) / 16f;
                    // 進めなかった＝終わり（ループ点に留まるのは 1 値のループなので足し続ける）。FamiTracker も終わった相対マクロは止まる
                    if (pitchPos == before && inst.pitch.loop != before) pitchDone = true;
                }
            }

            if (volSlide != 0)
                volume = Math.Max(0f, Math.Min(15f, volume + volSlide / 8f));

            if (portaTarget >= 0 && portaSpeed > 0)
            {
                float step = portaSpeed / 16f;
                if (pitch < portaTarget) pitch = Math.Min(pitch + step, portaTarget);
                else if (pitch > portaTarget) pitch = Math.Max(pitch - step, portaTarget);
            }
            if (slide != 0) pitch += slide / 16f;
            if (sweep != 0)
            {
                pitch += sweep;
                if (NesApu.NoteRange(ChannelKind.Pulse, pitch) != 0) { Cut(); return; } // 実機も範囲を出たら黙る
            }

            float arpOff = 0f;
            if (arpX != 0 || arpY != 0)
            {
                int k = arpStep % 3;
                arpOff = k == 0 ? 0 : (k == 1 ? arpX : arpY);
                arpStep++;
            }

            float vib = 0f;
            if (vibDepth > 0)
            {
                vib = (float)Math.Sin(vibPhase * Math.PI * 2.0) * vibDepth / 8f;
                vibPhase += vibSpeed / 64f;
                if (vibPhase >= 1f) vibPhase -= 1f;
            }

            float p = pitch + arpOff + seqArp + vib + pitchMacro;
            OutPitch = p;

            int duty = dutyOverride >= 0 ? dutyOverride : (seqDuty >= 0 ? seqDuty : DefaultDuty);
            int hwVol = NesApu.Volume((int)volume, seqVol);
            voice.hardware = hardware;
            voice.volume = hardware ? HardwareLevel(hwVol) : volume / 15f * (Math.Max(0, Math.Min(15, seqVol)) / 15f);
            voice.gate = true;

            if (voice.kind == ChannelKind.Dpcm)
            {
                // DPCM は音量を持たない（実機準拠なら全開、でなければ音量列で下げる）
                voice.volume = hardware ? 1f : volume / 15f;
                HwVolume = voice.SampleDone ? 0 : 15;
                return;
            }
            if (voice.kind == ChannelKind.Noise)
            {
                voice.noiseRate = ChipVoice.NoiseRateForPitch((int)Math.Round(p));
                voice.shortMode = (duty & 1) == 1;
                HwPeriod = 15 - Math.Clamp((int)Math.Round(p), 0, 15);
                HwShort = voice.shortMode;
                HwVolume = hwVol;
            }
            else
            {
                double hz = NoteText.MidiToHz(p);
                bool tri = voice.kind == ChannelKind.Triangle, saw = voice.kind == ChannelKind.Saw;
                bool nes = voice.kind == ChannelKind.Pulse || tri || voice.kind == ChannelKind.VrcPulse || saw;
                int t = tri ? NesApu.TrianglePeriod(hz) : voice.kind == ChannelKind.VrcPulse ? NesApu.Vrc6PulsePeriod(hz)
                    : voice.kind == ChannelKind.Saw ? NesApu.SawPeriod(hz) : NesApu.PulsePeriod(hz);
                bool audible = !nes || t >= (tri ? NesApu.TriangleMinPeriod : voice.kind == ChannelKind.Pulse ? NesApu.PulseMinPeriod : 1);
                // 実機準拠なら周期レジスタに丸めた音程（実機で鳴らない短い周期は無音）
                voice.freq = !hardware || !nes ? hz : !audible ? 0 : tri ? NesApu.TriangleHz(t) : saw ? NesApu.SawHz(t) : NesApu.PulseHz(t);
                voice.duty = voice.kind == ChannelKind.VrcPulse ? duty & 7 : duty & 3;
                if (voice.kind == ChannelKind.Wave) voice.wave = (inst?.PlayWave) ?? UniDAW.Instrument.DefaultWave;
                HwPeriod = t;
                HwDuty = voice.duty;
                HwVolume = audible ? hwVol : 0;
            }
        }

        int DefaultDuty => voice.kind == ChannelKind.Noise ? 0 : voice.kind == ChannelKind.VrcPulse ? 7 : 2;

        /// <summary>実機の 4 ビット音量 → 振幅（三角波は音量を持たないので 0 か全開）。</summary>
        float HardwareLevel(int v) => voice.kind == ChannelKind.Triangle ? (v > 0 ? 1f : 0f)
            : voice.kind == ChannelKind.Pulse ? NesApu.PulseLevel(v) : voice.kind == ChannelKind.Noise ? NesApu.NoiseLevel(v) : v / 15f;
    }
}
