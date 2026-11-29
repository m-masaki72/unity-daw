using System;
using System.Collections.Generic;
using System.Text;

namespace UniDAW
{
    /// <summary>NSF 書き出しの結果。</summary>
    public struct NsfExportReport
    {
        public int frames;
        public int bytes;
        public double seconds;
        /// <summary>NSF に入らなかったチャンネル（GB の波形メモリ・拡張音源）。</summary>
        public int skippedChannels;
        /// <summary>$C000-$FFFF（16 KB）に入らなかった DPCM サンプル。</summary>
        public int skippedSamples;

        public override string ToString()
        {
            string s = Loc.T($"{seconds:0.0} 秒（{frames} フレーム）・{bytes / 1024.0:0.0} KB。ミキサーは音量とミュートだけ反映（パン・EQ・センド・マスターは入りません）",
                $"{seconds:0.0} s ({frames} frames), {bytes / 1024.0:0.0} KB. Only mixer volume and mute are kept (no pan, EQ, sends or master)");
            if (skippedChannels > 0) s += Loc.T($"\n2A03・VRC6 にない {skippedChannels} チャンネルは入りません", $"\n{skippedChannels} channel(s) not on the 2A03 / VRC6 are left out");
            if (skippedSamples > 0) s += Loc.T($"\nDPCM サンプル {skippedSamples} 個が 16 KB に入りませんでした", $"\n{skippedSamples} DPCM sample(s) did not fit in 16 KB");
            return s;
        }
    }

    /// <summary>
    /// 曲を NSF（実機・エミュレーターで鳴る FC の音楽ファイル）に書き出す。
    /// エンジンを 1 フレーム（1/60 秒）ずつ進めて 2A03 のレジスタに書く値を記録し、それを流すだけの小さな 6502 ドライバを付ける。
    /// 音程・音量は <see cref="NesApu"/> で丸めた実機の値なので、「FC 実機準拠」で聴いた音と同じになる。
    /// </summary>
    public static class NsfExport
    {
        public const double FrameRate = 1789773.0 / 29780.5;
        const int BankSize = 0x1000;
        const int MaxBanks = 255;
        const byte EndFrame = 0xFF, Loop = 0xFE;

        /// <summary>
        /// レジスタ書き込みを読んで流すドライバ（$8000 に置く）。データは $9000-$9FFF の窓から 4 KB バンクを切り替えて読む。
        /// ゼロページ $00-$01 = 読み位置、$02 = 窓に出しているバンク。
        /// データは「レジスタ番号（$4000 からの差）, 値」の組の並び。$FF = このフレームはおしまい、$FE = 頭へ戻る。
        /// </summary>
        static readonly byte[] Driver =
        {
            // INIT $8000
            0xA9, 0x00, 0x85, 0x00,       // LDA #$00 / STA $00
            0xA9, 0x90, 0x85, 0x01,       // LDA #$90 / STA $01
            0xA9, 0x01, 0x85, 0x02,       // LDA #$01 / STA $02
            0x8D, 0xF9, 0x5F,             // STA $5FF9
            0xA9, 0x0F, 0x8D, 0x15, 0x40, // LDA #$0F / STA $4015
            0xA9, 0x40, 0x8D, 0x17, 0x40, // LDA #$40 / STA $4017
            0x60,                         // RTS
            // PLAY $801A
            0x20, 0x60, 0x80,             // loop: JSR read
            0xC9, 0xFF, 0xF0, 0x2C,       // CMP #$FF / BEQ done
            0xC9, 0xFE, 0xF0, 0x29,       // CMP #$FE / BEQ restart
            0xAA,                         // TAX
            0x20, 0x60, 0x80,             // JSR read
            0xE0, 0x20, 0xB0, 0x06,       // CPX #$20 / BCS vrc
            0x9D, 0x00, 0x40,             // STA $4000,X（$00-$17 = 2A03）
            0x4C, 0x1A, 0x80,             // JMP loop
            0xE0, 0x28, 0xB0, 0x06,       // vrc: CPX #$28 / BCS va
            0x9D, 0xE0, 0x8F,             // STA $8FE0,X（$20-$23 = VRC6 $9000-$9003）
            0x4C, 0x1A, 0x80,             // JMP loop
            0xE0, 0x30, 0xB0, 0x06,       // va: CPX #$30 / BCS vb
            0x9D, 0xD8, 0x9F,             // STA $9FD8,X（$28-$2A = $A000-$A002）
            0x4C, 0x1A, 0x80,             // JMP loop
            0x9D, 0xD0, 0xAF,             // vb: STA $AFD0,X（$30-$32 = $B000-$B002）
            0x4C, 0x1A, 0x80,             // JMP loop
            0x60,                         // done: RTS
            0xA9, 0x00, 0x85, 0x00,       // restart: LDA #$00 / STA $00
            0xA9, 0x90, 0x85, 0x01,       // LDA #$90 / STA $01
            0xA9, 0x01, 0x85, 0x02,       // LDA #$01 / STA $02
            0x8D, 0xF9, 0x5F,             // STA $5FF9
            0x4C, 0x1A, 0x80,             // JMP loop
            // read $8060：A = 次の 1 バイト（Y を壊す）
            0xA0, 0x00, 0xB1, 0x00,       // LDY #0 / LDA ($00),Y
            0xE6, 0x00, 0xD0, 0x15,       // INC $00 / BNE r1
            0xE6, 0x01, 0x48,             // INC $01 / PHA
            0xA5, 0x01, 0xC9, 0xA0,       // LDA $01 / CMP #$A0
            0xD0, 0x0B,                   // BNE r2
            0xA9, 0x90, 0x85, 0x01,       // LDA #$90 / STA $01
            0xE6, 0x02, 0xA5, 0x02,       // INC $02 / LDA $02
            0x8D, 0xF9, 0x5F,             // STA $5FF9
            0x68,                         // r2: PLA
            0x60,                         // r1: RTS
        };

        const ushort LoadAddress = 0x8000, InitAddress = 0x8000, PlayAddress = 0x801A;
        // ドライバの中の「データの最初のバンク」の即値（INIT と restart の LDA #$01）
        const int InitBankOperand = 0x09, RestartBankOperand = 0x57;
        const int SampleBase = 0xC000, SampleSpace = 0x4000;

        public static byte[] Export(Song song, out NsfExportReport report, string artist = null, string copyright = "", double maxSeconds = 600)
        {
            if (song == null) throw new ArgumentNullException(nameof(song));
            var samples = PlaceSamples(song, out var addr, out int sampleBytes, out int skippedSamples);
            int sampleBanks = (sampleBytes + BankSize - 1) / BankSize;
            var data = RecordRegisters(song, maxSeconds, out int frames, addr, out int skippedChannels);
            if (data.Count > BankSize * (MaxBanks - 1 - sampleBanks))
                throw new InvalidOperationException(Loc.T("曲が長すぎて NSF に入りません", "The song is too long to fit in an NSF"));

            int banks = (data.Count + BankSize - 1) / BankSize;
            var nsf = new byte[0x80 + BankSize * (1 + sampleBanks + banks)];
            WriteHeader(nsf, song.title, artist ?? song.artist ?? "", copyright);
            if (song.chip == ChipBase.Famicom && song.expansion == ChipExpansion.Vrc6) nsf[0x7B] = 0x01; // 拡張音源：VRC6
            // サンプルはバンク 1 から置いて $C000- に見せ、レジスタの記録はその後ろのバンクから読む
            for (int i = 0; i < sampleBanks; i++) nsf[0x74 + i] = (byte)(1 + i);
            Array.Copy(Driver, 0, nsf, 0x80, Driver.Length);
            nsf[0x80 + InitBankOperand] = nsf[0x80 + RestartBankOperand] = (byte)(1 + sampleBanks);
            samples.CopyTo(nsf, 0x80 + BankSize);
            data.CopyTo(nsf, 0x80 + BankSize * (1 + sampleBanks));
            report = new NsfExportReport { frames = frames, bytes = nsf.Length, seconds = frames / FrameRate, skippedChannels = skippedChannels, skippedSamples = skippedSamples };
            return nsf;
        }

        static void WriteHeader(byte[] h, string title, string artist, string copyright)
        {
            Encoding.ASCII.GetBytes("NESM\x1A").CopyTo(h, 0);
            h[5] = 1;     // バージョン
            h[6] = 1;     // 曲数
            h[7] = 1;     // 最初の曲
            Put16(h, 0x08, LoadAddress);
            Put16(h, 0x0A, InitAddress);
            Put16(h, 0x0C, PlayAddress);
            PutText(h, 0x0E, title);
            PutText(h, 0x2E, artist);
            PutText(h, 0x4E, copyright);
            Put16(h, 0x6E, 16639);           // NTSC 1 フレームの µs
            for (int i = 0; i < 8; i++) h[0x70 + i] = (byte)i; // バンク切り替えあり（$8000 = ドライバ、$9000 = データ窓）
            Put16(h, 0x78, 19997);
        }

        static void Put16(byte[] b, int at, int v)
        {
            b[at] = (byte)v;
            b[at + 1] = (byte)(v >> 8);
        }

        /// <summary>32 バイトの ASCII 欄（ASCII 以外は ? に置き換え、末尾は 0）。</summary>
        static void PutText(byte[] b, int at, string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            for (int i = 0; i < s.Length && i < 31; i++)
                b[at + i] = (byte)(s[i] >= 0x20 && s[i] < 0x7F ? s[i] : '?');
        }

        /// <summary>曲 1 周ぶん、フレームごとに変わったレジスタの書き込みを記録する（最後に頭へ戻る印）。</summary>
        /// <summary>DPCM のサンプルを $C000 から 64 バイト境界に並べる（入らないものは -1）。</summary>
        static byte[] PlaceSamples(Song song, out int[] addr, out int size, out int skipped)
        {
            var list = song.Kind(Song.BaseChannels) == ChannelKind.Dpcm ? song.samples : new List<DpcmSample>();
            addr = new int[list.Count];
            var buf = new byte[SampleSpace];
            size = 0;
            skipped = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i]?.data;
                int at = (size + 63) / 64 * 64;
                if (d == null || d.Length == 0 || at + d.Length > SampleSpace) { addr[i] = -1; if (d != null && d.Length > 0) skipped++; continue; }
                Array.Copy(d, 0, buf, at, d.Length);
                addr[i] = SampleBase + at;
                size = at + d.Length;
            }
            Array.Resize(ref buf, size);
            return buf;
        }

        internal static List<byte> RecordRegisters(Song song, double maxSeconds, out int frames) =>
            RecordRegisters(song, maxSeconds, out frames, new int[0], out _);

        static List<byte> RecordRegisters(Song song, double maxSeconds, out int frames, int[] sampleAddr, out int skippedChannels)
        {
            const int perFrame = 400;
            var e = new ChipEngine(FrameRate * perFrame) { Song = song, EmitNoteEvents = false };
            e.Play();
            var buf = new float[perFrame];
            var shadow = new int[0x40];
            for (int i = 0; i < shadow.Length; i++) shadow[i] = -1;
            var outp = new List<byte>(1 << 16);
            void W(int reg, int v)
            {
                if (shadow[reg] == v) return;
                shadow[reg] = v;
                outp.Add((byte)reg);
                outp.Add((byte)v);
            }

            W(0x01, 0x08); // スイープは使わない（負方向にして低音の消音を避ける）
            W(0x05, 0x08);
            bool vrc6 = song.chip == ChipBase.Famicom && song.expansion == ChipExpansion.Vrc6;
            if (vrc6) W(0x23, 0x00); // VRC6 の周波数制御（$9003）を普通に
            skippedChannels = 0;
            for (int c = 0; c < song.Channels; c++) if (!OnApu(song.Kind(c), vrc6)) skippedChannels++;
            var starts = new int[song.Channels];
            frames = 0;
            int max = (int)(maxSeconds * FrameRate);
            while (frames < max)
            {
                e.Render(buf, 0, perFrame, 1);
                for (int c = 0; c < song.Channels; c++) WriteChannel(song, e, c, W, sampleAddr, ref starts[c]);
                outp.Add(EndFrame);
                frames++;
                if (e.SongLoopCount >= 1) break;
            }
            outp.Add(Loop);
            return outp;
        }

        static bool OnApu(ChannelKind k, bool vrc6) => k == ChannelKind.Pulse || k == ChannelKind.Triangle || k == ChannelKind.Noise || k == ChannelKind.Dpcm
            || vrc6 && (k == ChannelKind.VrcPulse || k == ChannelKind.Saw);

        static void WriteChannel(Song song, ChipEngine e, int c, Action<int, int> w, int[] sampleAddr, ref int starts)
        {
            var ch = e.GetChannel(c);
            var mix = song.Mix(c);
            bool solo = false;
            for (int i = 0; i < song.Channels; i++) solo |= song.Mix(i).solo;
            bool muted = mix.mute || (solo && !mix.solo);
            int vol = muted ? 0 : Math.Clamp((int)Math.Round(ch.HwVolume * Math.Min(1f, mix.Gain)), 0, 15);
            if (vol == 0 && ch.HwVolume > 0 && !muted && mix.Gain > 0) vol = 1;

            switch (song.Kind(c))
            {
                case ChannelKind.Pulse:
                    if (c > 1) return;
                    int b = c * 4;
                    w(b, (ch.HwDuty << 6) | 0x30 | vol);
                    if (vol == 0) return;
                    w(b + 2, ch.HwPeriod & 0xFF);
                    w(b + 3, 0x08 | (ch.HwPeriod >> 8)); // 上位が変わったときだけ書く（毎回書くと位相が戻ってプツッと鳴る）
                    break;
                case ChannelKind.Triangle:
                    w(0x08, vol > 0 ? 0xFF : 0x80);
                    if (vol == 0) return;
                    w(0x0A, ch.HwPeriod & 0xFF);
                    w(0x0B, 0x08 | (ch.HwPeriod >> 8));
                    break;
                case ChannelKind.Dpcm:
                    // 鳴らし直しは $4015 の DMC ビットを一度落として立て直す。鳴り終わり・ノートオフでは落とす
                    var smp = ch.HwSample;
                    int si = smp != null ? song.samples.IndexOf(smp) : -1;
                    if (ch.HwSampleStarts != starts && vol > 0 && si >= 0 && si < sampleAddr.Length && sampleAddr[si] >= 0)
                    {
                        w(0x10, (smp.loop ? 0x40 : 0) | (smp.rate & 15));
                        w(0x12, (sampleAddr[si] - SampleBase) / 64);
                        w(0x13, Math.Min(255, (smp.data.Length - 1) / 16));
                        w(0x15, 0x0F);
                        w(0x15, 0x1F);
                    }
                    else if (ch.HwVolume == 0 || vol == 0) w(0x15, 0x0F);
                    starts = ch.HwSampleStarts;
                    break;
                case ChannelKind.Noise:
                    w(0x0C, 0x30 | vol);
                    if (vol == 0) return;
                    w(0x0E, (ch.HwShort ? 0x80 : 0) | ch.HwPeriod);
                    w(0x0F, 0x08);
                    break;
                case ChannelKind.VrcPulse:
                {
                    // VRC6 の矩形波：$9000 / $A000 = デューティ・音量、+1 = 周期の下位、+2 = 有効 + 上位 4 ビット
                    int n = 0;
                    for (int i = 0; i < c; i++) if (song.Kind(i) == ChannelKind.VrcPulse) n++;
                    if (n > 1 || song.expansion != ChipExpansion.Vrc6) return;
                    int r = 0x20 + n * 8;
                    w(r, ((ch.HwDuty & 7) << 4) | vol);
                    if (vol == 0) return;
                    w(r + 1, ch.HwPeriod & 0xFF);
                    w(r + 2, 0x80 | (ch.HwPeriod >> 8));
                    break;
                }
                case ChannelKind.Saw:
                    // ノコギリ波：$B000 = 足し込む量（0-42、音量に当たる）
                    if (song.expansion != ChipExpansion.Vrc6) return;
                    w(0x30, vol * 42 / 15);
                    if (vol == 0) return;
                    w(0x31, ch.HwPeriod & 0xFF);
                    w(0x32, 0x80 | (ch.HwPeriod >> 8));
                    break;
                default:
                    return; // 2A03 にない音源
            }
        }
    }
}
