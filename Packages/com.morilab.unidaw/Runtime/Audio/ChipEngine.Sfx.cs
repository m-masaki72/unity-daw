using System;

namespace UniDAW
{
    /// <summary>
    /// 効果音：短い Song を 1 回だけ鳴らし、その間は効果音が使うチャンネルを BGM から借りる（NES のドライバと同じ）。
    /// BGM は裏で進み続け、効果音が終わるとそのチャンネルは BGM に戻る。
    /// 効果音ごとに子の <see cref="ChipEngine"/> を使うので、楽器・エフェクト（Fxx 以外の全列）は曲と同じに鳴る。
    /// </summary>
    public sealed partial class ChipEngine
    {
        /// <summary>同時に鳴らせる効果音の数（チャンネル数と同じ。重なるチャンネルは取り合う）。</summary>
        public const int SfxSlots = Song.BaseChannels;

        sealed class SfxSlot
        {
            public ChipEngine engine;
            public int mask;
            public int priority;
            public bool active;
        }

        readonly bool isSfx;
        SfxSlot[] sfx;
        readonly ChipChannel[] mixChannels = new ChipChannel[Channels];
        readonly bool[] mixMute = new bool[Channels];

        /// <summary>今効果音に借りられているチャンネルのビット（bit c = チャンネル c）。</summary>
        public volatile int SfxChannels;

        ChipEngine(double sampleRate, bool sfxChild) : this(sampleRate)
        {
            isSfx = sfxChild;
            EmitNoteEvents = false;
            EmitBeatEvents = false;
        }

        /// <summary>
        /// 効果音を鳴らす。<paramref name="sfx"/> の順序表を頭から 1 回だけ再生し、ノートのあるチャンネルを BGM から借りる。
        /// 借りたいチャンネルに鳴っている効果音があれば、優先度が同じか低いものは止めて置き換え、高いものがあれば鳴らさない。
        /// </summary>
        /// <param name="channelMask">借りるチャンネルのビット。0 なら効果音のノートがあるチャンネルから決める。</param>
        /// <returns>借りるチャンネルが無く鳴らせないとき false。</returns>
        public bool PlaySfx(Song sfx, int priority = 0, int channelMask = 0)
        {
            if (isSfx || sfx == null) return false;
            int mask = channelMask != 0 ? channelMask & ((1 << Channels) - 1) : SfxChannelMask(sfx);
            if (mask == 0) return false;
            if (this.sfx == null)
            {
                var slots = new SfxSlot[SfxSlots];
                for (int i = 0; i < slots.Length; i++) slots[i] = new SfxSlot { engine = new ChipEngine(sampleRate, true) };
                this.sfx = slots; // スロットはオーディオスレッドがコマンドを受け取る前に揃っている
            }
            commands.Enqueue(new Command { type = CmdType.PlaySfx, a = mask, b = priority, obj = sfx });
            return true;
        }

        /// <summary>鳴っている効果音をすべて止め、チャンネルを BGM に返す。</summary>
        public void StopSfx() => commands.Enqueue(new Command { type = CmdType.StopSfx });

        /// <summary>効果音のノートがあるチャンネルのビット（順序表に出てくるパターンだけ見る）。</summary>
        public static int SfxChannelMask(Song sfx)
        {
            int mask = 0;
            if (sfx?.order == null) return 0;
            foreach (int pi in sfx.order)
            {
                var p = sfx.GetPattern(pi);
                if (p?.tracks == null) continue;
                for (int c = 0; c < Channels && c < p.tracks.Length; c++)
                {
                    var cells = p.tracks[c].cells;
                    if (cells == null) continue;
                    foreach (var cell in cells)
                        if (cell.note >= 0) { mask |= 1 << c; break; }
                }
            }
            return mask;
        }

        // ---- オーディオスレッド ----------------------------------------------------

        void StartSfx(Song s, int mask, int priority)
        {
            if (sfx == null) return;
            foreach (var slot in sfx)
                if (slot.active && (slot.mask & mask) != 0 && slot.priority > priority) return;
            SfxSlot free = null;
            foreach (var slot in sfx)
            {
                if (slot.active && (slot.mask & mask) != 0) EndSfx(slot);
                if (!slot.active && free == null) free = slot;
            }
            if (free == null) return;
            var e = free.engine;
            e.song = s;
            e.StartPlayback(false, 0, 0, 0);
            free.mask = mask;
            free.priority = priority;
            free.active = true;
            UpdateSfxChannels();
        }

        void EndSfx(SfxSlot slot)
        {
            slot.engine.StopNow();
            slot.active = false;
            UpdateSfxChannels();
        }

        void StopAllSfx()
        {
            if (sfx == null) return;
            foreach (var slot in sfx)
                if (slot.active) EndSfx(slot);
        }

        void UpdateSfxChannels()
        {
            int m = 0;
            if (sfx != null)
                foreach (var slot in sfx)
                    if (slot.active) m |= slot.mask;
            SfxChannels = m;
        }

        /// <summary>効果音を 1 サンプル進める（曲の 1 周が終わったらチャンネルを返す）。</summary>
        void StepSfx()
        {
            foreach (var slot in sfx)
            {
                if (!slot.active) continue;
                var e = slot.engine;
                e.samplesToTick -= 1.0;
                if (e.samplesToTick <= 0)
                {
                    e.Tick(e.song);
                    e.samplesToTick += e.SamplesPerTick(e.song);
                }
                if (!e.playing) EndSfx(slot);
            }
        }

        /// <summary>このサンプルでミックスするチャンネル（効果音が借りているところは効果音のチャンネル）。</summary>
        ChipChannel[] ChannelsForMix()
        {
            int m = SfxChannels;
            if (m == 0) return channels;
            for (int c = 0; c < Channels; c++)
            {
                mixChannels[c] = channels[c];
                if ((m & (1 << c)) == 0) continue;
                foreach (var slot in sfx)
                    if (slot.active && (slot.mask & (1 << c)) != 0) mixChannels[c] = slot.engine.channels[c];
            }
            return mixChannels;
        }

        /// <summary>ミュート（レイヤーの抜き差し）は BGM にだけ効かせ、効果音は鳴らす。</summary>
        bool[] MuteForMix()
        {
            int m = SfxChannels;
            if (m == 0) return Mute;
            for (int c = 0; c < Channels; c++) mixMute[c] = Mute[c] && (m & (1 << c)) == 0;
            return mixMute;
        }
    }
}
