using System;
using System.Text;

namespace UniDAW
{
    /// <summary>WAV（PCM 8/16/24/32 ビット・float 32 ビット）をモノラル float に読む。DPCM サンプルの取り込み用。</summary>
    public static class WavReader
    {
        /// <summary>バイト列を読む。読めない形式は例外。</summary>
        public static float[] ReadMono(byte[] wav, out int sampleRate)
        {
            if (wav == null || wav.Length < 12 || Tag(wav, 0) != "RIFF" || Tag(wav, 8) != "WAVE")
                throw new FormatException(Loc.T("WAV ファイルではありません", "Not a WAV file"));
            int format = 0, channels = 0, bits = 0;
            sampleRate = 0;
            int pos = 12;
            while (pos + 8 <= wav.Length)
            {
                string id = Tag(wav, pos);
                int size = BitConverter.ToInt32(wav, pos + 4);
                int body = pos + 8;
                if (size < 0 || body + size > wav.Length) size = wav.Length - body;
                if (id == "fmt " && size >= 16)
                {
                    format = BitConverter.ToUInt16(wav, body);
                    channels = BitConverter.ToUInt16(wav, body + 2);
                    sampleRate = BitConverter.ToInt32(wav, body + 4);
                    bits = BitConverter.ToUInt16(wav, body + 14);
                    // WAVE_FORMAT_EXTENSIBLE はサブフォーマットの先頭 2 バイトが本当の形式
                    if (format == 0xFFFE && size >= 26) format = BitConverter.ToUInt16(wav, body + 24);
                }
                else if (id == "data")
                {
                    if (channels <= 0 || sampleRate <= 0) break;
                    return Decode(wav, body, size, format, channels, bits);
                }
                pos = body + size + (size & 1);
            }
            throw new FormatException(Loc.T("WAV の形式を読めません", "Unreadable WAV format"));
        }

        static float[] Decode(byte[] b, int start, int size, int format, int channels, int bits)
        {
            int bytes = bits / 8;
            bool pcm = format == 1 && (bits == 8 || bits == 16 || bits == 24 || bits == 32);
            bool flt = format == 3 && bits == 32;
            if (!pcm && !flt) throw new FormatException(Loc.T($"対応していない WAV です（形式 {format}・{bits} ビット）", $"Unsupported WAV (format {format}, {bits}-bit)"));
            int frame = bytes * channels, frames = size / frame;
            var mono = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                double sum = 0;
                for (int c = 0; c < channels; c++)
                {
                    int o = start + i * frame + c * bytes;
                    sum += flt ? BitConverter.ToSingle(b, o)
                        : bits == 8 ? (b[o] - 128) / 128.0
                        : bits == 16 ? BitConverter.ToInt16(b, o) / 32768.0
                        : bits == 24 ? ((b[o] | b[o + 1] << 8 | (sbyte)b[o + 2] << 16) / 8388608.0)
                        : BitConverter.ToInt32(b, o) / 2147483648.0;
                }
                mono[i] = (float)(sum / channels);
            }
            return mono;
        }

        static string Tag(byte[] b, int o) => o + 4 <= b.Length ? Encoding.ASCII.GetString(b, o, 4) : "";
    }
}
