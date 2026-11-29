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

        public override string ToString() =>
            Loc.T($"{seconds:0.0} 秒（{frames} フレーム）・{bytes / 1024.0:0.0} KB。ミキサーは音量とミュートだけ反映（パン・EQ・センド・マスターは入りません）",
                $"{seconds:0.0} s ({frames} frames), {bytes / 1024.0:0.0} KB. Only mixer volume and mute are kept (no pan, EQ, sends or master)");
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
            0x20, 0x42, 0x80,             // loop: JSR read
            0xC9, 0xFF, 0xF0, 0x0E,       // CMP #$FF / BEQ done
            0xC9, 0xFE, 0xF0, 0x0B,       // CMP #$FE / BEQ restart
            0xAA,                         // TAX
            0x20, 0x42, 0x80,             // JSR read
            0x9D, 0x00, 0x40,             // STA $4000,X
            0x4C, 0x1A, 0x80,             // JMP loop
            0x60,                         // done: RTS
            0xA9, 0x00, 0x85, 0x00,       // restart: LDA #$00 / STA $00
            0xA9, 0x90, 0x85, 0x01,       // LDA #$90 / STA $01
            0xA9, 0x01, 0x85, 0x02,       // LDA #$01 / STA $02
            0x8D, 0xF9, 0x5F,             // STA $5FF9
            0x4C, 0x1A, 0x80,             // JMP loop
            // read $8042：A = 次の 1 バイト（Y を壊す）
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

        public static byte[] Export(Song song, out NsfExportReport report, string artist = "", string copyright = "", double maxSeconds = 600)
        {
            if (song == null) throw new ArgumentNullException(nameof(song));
            var data = RecordRegisters(song, maxSeconds, out int frames);
            if (data.Count > BankSize * (MaxBanks - 1))
                throw new InvalidOperationException(Loc.T("曲が長すぎて NSF に入りません", "The song is too long to fit in an NSF"));

            int banks = (data.Count + BankSize - 1) / BankSize;
            var nsf = new byte[0x80 + BankSize * (1 + banks)];
            WriteHeader(nsf, song.title, artist, copyright);
            Array.Copy(Driver, 0, nsf, 0x80, Driver.Length);
            data.CopyTo(nsf, 0x80 + BankSize);
            report = new NsfExportReport { frames = frames, bytes = nsf.Length, seconds = frames / FrameRate };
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
        internal static List<byte> RecordRegisters(Song song, double maxSeconds, out int frames)
        {
            const int perFrame = 400;
            var e = new ChipEngine(FrameRate * perFrame) { Song = song, EmitNoteEvents = false };
            e.Play();
            var buf = new float[perFrame];
            var shadow = new int[0x18];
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
            frames = 0;
            int max = (int)(maxSeconds * FrameRate);
            while (frames < max)
            {
                e.Render(buf, 0, perFrame, 1);
                for (int c = 0; c < ChipEngine.Channels; c++) WriteChannel(song, e, c, W);
                outp.Add(EndFrame);
                frames++;
                if (e.SongLoopCount >= 1) break;
            }
            outp.Add(Loop);
            return outp;
        }

        static void WriteChannel(Song song, ChipEngine e, int c, Action<int, int> w)
        {
            var ch = e.GetChannel(c);
            var mix = song.Mix(c);
            bool solo = false;
            for (int i = 0; i < ChipEngine.Channels; i++) solo |= song.Mix(i).solo;
            bool muted = mix.mute || (solo && !mix.solo);
            int vol = muted ? 0 : Math.Clamp((int)Math.Round(ch.HwVolume * Math.Min(1f, mix.Gain)), 0, 15);
            if (vol == 0 && ch.HwVolume > 0 && !muted && mix.Gain > 0) vol = 1;

            switch (Song.Kinds[c])
            {
                case ChannelKind.Pulse:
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
                default:
                    w(0x0C, 0x30 | vol);
                    if (vol == 0) return;
                    w(0x0E, (ch.HwShort ? 0x80 : 0) | ch.HwPeriod);
                    w(0x0F, 0x08);
                    break;
            }
        }
    }
}
