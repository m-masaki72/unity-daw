using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace UniDAW.Tests
{
    /// <summary>書き出した NSF を小さな 6502 で実際に動かして確かめる。</summary>
    public class NsfExportTests
    {
        /// <summary>ドライバが使う命令だけの 6502 と NSF のバンク切り替え。APU への書き込みを記録する。</summary>
        sealed class Mini6502
        {
            readonly byte[] nsf;
            readonly byte[] ram = new byte[0x800];
            readonly int[] bank = new int[8];
            byte a, x, y, sp = 0xFD;
            bool z, n, c;
            public readonly Dictionary<int, int> Apu = new Dictionary<int, int>();
            public int Writes, BankSwitches;

            public Mini6502(byte[] nsf)
            {
                this.nsf = nsf;
                for (int i = 0; i < 8; i++) bank[i] = nsf[0x70 + i];
            }

            byte Read(int addr)
            {
                if (addr < 0x2000) return ram[addr & 0x7FF];
                if (addr >= 0x8000)
                {
                    int off = 0x80 + bank[(addr - 0x8000) >> 12] * 0x1000 + (addr & 0xFFF);
                    return off < nsf.Length ? nsf[off] : (byte)0;
                }
                return 0;
            }

            public byte Peek(int addr) => Read(addr);

            void Write(int addr, byte v)
            {
                if (addr < 0x2000) ram[addr & 0x7FF] = v;
                else if (addr >= 0x5FF8 && addr <= 0x5FFF) { bank[addr - 0x5FF8] = v; BankSwitches++; }
                else if (addr >= 0x4000 && addr < 0x4018) { Apu[addr] = v; Writes++; }
                else if ((addr & 0x8FFC) == 0x8000 && addr >= 0x9000 && addr < 0xC000) { Apu[addr] = v; Writes++; } // VRC6
            }

            void Flags(byte v) { z = v == 0; n = (v & 0x80) != 0; }
            void Push(byte v) => ram[0x100 + sp--] = v;
            byte Pop() => ram[0x100 + ++sp];

            /// <summary>サブルーチンを RTS で戻るまで実行する。</summary>
            public void Call(int addr)
            {
                Push(0xFF); Push(0xFE); // 戻り先 $FFFF（ここに来たら終わり）
                int pc = addr, guard = 1_000_000;
                while (pc != 0xFFFF)
                {
                    if (--guard == 0) throw new Exception("6502 が止まらない");
                    byte op = Read(pc++);
                    int Imm() => Read(pc++);
                    int Abs() { int lo = Read(pc++); return lo | (Read(pc++) << 8); }
                    switch (op)
                    {
                        case 0xA9: a = (byte)Imm(); Flags(a); break;
                        case 0xA5: a = Read(Imm()); Flags(a); break;
                        case 0xB1: { int zp = Imm(); int p = Read(zp) | (Read((zp + 1) & 0xFF) << 8); a = Read((p + y) & 0xFFFF); Flags(a); break; }
                        case 0xA0: y = (byte)Imm(); Flags(y); break;
                        case 0x85: Write(Imm(), a); break;
                        case 0x8D: Write(Abs(), a); break;
                        case 0x9D: Write((Abs() + x) & 0xFFFF, a); break;
                        case 0xAA: x = a; Flags(x); break;
                        case 0xE0: { int v = Imm(); c = x >= v; Flags((byte)(x - v)); break; }
                        case 0xB0: { sbyte o = (sbyte)Imm(); if (c) pc += o; break; }
                        case 0xC9: { int v = Imm(); c = a >= v; Flags((byte)(a - v)); break; }
                        case 0xE6: { int zp = Imm(); byte v = (byte)(Read(zp) + 1); Write(zp, v); Flags(v); break; }
                        case 0xF0: { sbyte o = (sbyte)Imm(); if (z) pc += o; break; }
                        case 0xD0: { sbyte o = (sbyte)Imm(); if (!z) pc += o; break; }
                        case 0x4C: pc = Abs(); break;
                        case 0x20: { int t = Abs(); int ret = pc - 1; Push((byte)(ret >> 8)); Push((byte)ret); pc = t; break; }
                        case 0x60: { int lo = Pop(); int hi = Pop(); pc = ((hi << 8) | lo) + 1; pc &= 0xFFFF; break; }
                        case 0x48: Push(a); break;
                        case 0x68: a = Pop(); Flags(a); break;
                        default: throw new Exception($"未対応の命令 ${op:X2} @ ${pc - 1:X4}");
                    }
                }
            }
        }

        static int U16(byte[] b, int at) => b[at] | (b[at + 1] << 8);

        [Test]
        public void Driver_TriggersDpcmSampleFromC000()
        {
            var s = Song.CreateDefault(16);
            s.SetChips(ChipBase.Famicom, true, ChipExpansion.None, 4);
            s.patterns[0].tracks[4].cells[0] = Cell.NoteCell(1, -1); // S01 = Snare
            var nsf = NsfExport.Export(s, out var rep);
            Assert.AreEqual(0, rep.skippedSamples);
            Assert.AreEqual(1, nsf[0x74], "$C000 にサンプルのバンク");
            var cpu = new Mini6502(nsf);
            cpu.Call(U16(nsf, 0x0A));
            for (int f = 0; f < 2; f++) cpu.Call(U16(nsf, 0x0C));
            Assert.AreEqual(0x1F, cpu.Apu[0x4015], "DMC を鳴らしている");
            Assert.AreEqual(15, cpu.Apu[0x4010] & 15, "レート");
            var snare = s.samples[1].data;
            Assert.AreEqual((snare.Length - 1) / 16, cpu.Apu[0x4013]);
            int addr = 0xC000 + cpu.Apu[0x4012] * 64;
            for (int i = 0; i < 16; i++) Assert.AreEqual(snare[i], cpu.Peek(addr + i), "サンプルの中身");
        }

        [Test]
        public void Export_SkipsChannelsNotOnApu()
        {
            var s = Song.CreateDefault(16);
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.Vrc6, 4);
            NsfExport.Export(s, out var rep);
            Assert.AreEqual(0, rep.skippedChannels, "VRC6 は入る");
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.N163, 4);
            NsfExport.Export(s, out rep);
            Assert.AreEqual(4, rep.skippedChannels, "N163 は入らない");
            s.SetChips(ChipBase.GameBoy, false, ChipExpansion.None, 4);
            NsfExport.Export(s, out rep);
            Assert.AreEqual(1, rep.skippedChannels, "GB の Wave は入らない");
        }

        [Test]
        public void Driver_PlaysVrc6PulseAndSaw()
        {
            var s = Song.CreateDefault(16);
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.Vrc6, 4);
            s.patterns[0].tracks[5].cells[0] = Cell.NoteCell(69, Song.InstLead); // VRC6 矩形波 2 = A4
            s.patterns[0].tracks[6].cells[0] = Cell.NoteCell(57, Song.InstLead); // ノコギリ波 = A3
            var nsf = NsfExport.Export(s, out _);
            Assert.AreEqual(1, nsf[0x7B], "拡張音源に VRC6");
            var cpu = new Mini6502(nsf);
            cpu.Call(U16(nsf, 0x0A));
            for (int f = 0; f < 3; f++) cpu.Call(U16(nsf, 0x0C));
            Assert.AreEqual(0, cpu.Apu[0x9003]);
            int pulse = cpu.Apu[0xA001] | ((cpu.Apu[0xA002] & 0x0F) << 8);
            Assert.AreEqual(NesApu.Vrc6PulsePeriod(440), pulse, "A4 の周期（2 本目の矩形波）");
            Assert.AreEqual(0x80, cpu.Apu[0xA002] & 0x80, "有効");
            Assert.Greater(cpu.Apu[0xA000] & 0x0F, 0, "音量");
            int saw = cpu.Apu[0xB001] | ((cpu.Apu[0xB002] & 0x0F) << 8);
            Assert.AreEqual(NesApu.SawPeriod(220), saw, "A3 のノコギリ波の周期");
            Assert.That(cpu.Apu[0xB000], Is.InRange(1, 42));
            Assert.IsFalse(cpu.Apu.ContainsKey(0x9001), "鳴らしていない 1 本目は周期を書かない");
        }

        [Test]
        public void Header_IsValid()
        {
            var s = Song.CreateDefault(16);
            s.title = "Test Song";
            var nsf = NsfExport.Export(s, out var rep);
            Assert.AreEqual("NESM\x1A", System.Text.Encoding.ASCII.GetString(nsf, 0, 5));
            Assert.AreEqual(1, nsf[6]);
            Assert.AreEqual("Test Song", System.Text.Encoding.ASCII.GetString(nsf, 0x0E, 9));
            Assert.AreEqual(0, (nsf.Length - 0x80) % 0x1000, "4 KB バンク単位");
            Assert.Greater(rep.frames, 0);
        }

        [Test]
        public void Driver_PlaysNoteWithHardwarePeriod()
        {
            var s = Song.CreateDefault(16);
            s.patterns[0].tracks[0].cells[0] = Cell.NoteCell(69, Song.InstLead);    // A4
            s.patterns[0].tracks[2].cells[0] = Cell.NoteCell(45, Song.InstBass);    // A2
            var nsf = NsfExport.Export(s, out _);
            var cpu = new Mini6502(nsf);
            cpu.Call(U16(nsf, 0x0A));
            for (int f = 0; f < 3; f++) cpu.Call(U16(nsf, 0x0C));
            Assert.AreEqual(0x0F, cpu.Apu[0x4015]);
            int pulse = cpu.Apu[0x4002] | ((cpu.Apu[0x4003] & 7) << 8);
            Assert.AreEqual(NesApu.PulsePeriod(440), pulse, "A4 の周期");
            Assert.Greater(cpu.Apu[0x4000] & 0x0F, 0, "音量が入っている");
            int tri = cpu.Apu[0x400A] | ((cpu.Apu[0x400B] & 7) << 8);
            Assert.AreEqual(NesApu.TrianglePeriod(110), tri, "A2 の三角波の周期");
        }

        [Test]
        public void Driver_RunsWholeSongAcrossBanksAndLoops()
        {
            var s = DemoSongs.BuildFortressSong();
            var nsf = NsfExport.Export(s, out var rep);
            Assert.Greater(nsf.Length, 0x80 + 0x1000 * 3, "複数バンクにまたがる長さ");
            var cpu = new Mini6502(nsf);
            cpu.Call(U16(nsf, 0x0A));
            Dictionary<int, int> first = null;
            for (int f = 0; f < rep.frames + 200; f++)
            {
                cpu.Call(U16(nsf, 0x0C));
                if (f == 199) first = new Dictionary<int, int>(cpu.Apu);
            }
            Assert.Greater(cpu.BankSwitches, 3, "データ窓のバンクを切り替えて読んだ");
            Assert.Greater(cpu.Writes, 1000);
            // 頭に戻った 2 周目の同じ位置で、レジスタが 1 周目と同じ
            foreach (var kv in first) Assert.AreEqual(kv.Value, cpu.Apu[kv.Key], $"${kv.Key:X4}");
        }
    }
}
