using System;
using System.Collections.Generic;
using UniDAW.Editor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    /// <summary>テスト共通の曲・ウィンドウ・エンジン補助（<c>using static UniDAW.Tests.TestUtil;</c> で使う）。</summary>
    public static class TestUtil
    {
        /// <summary>150bpm・1 拍 4 行・speed 6（1 ティック 800 サンプル @48kHz）の空の曲。</summary>
        public static Song MakeSong(int length = 16)
        {
            var s = Song.CreateDefault(length);
            s.bpm = 150;
            s.rowsPerBeat = 4;
            s.speed = 6;
            return s;
        }

        /// <summary>曲を開いたウィンドウで body を実行し、終わったら両方破棄する。</summary>
        public static void WithWindow(Song song, Action<UniDAWWindow, Song> body)
        {
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                body(w, song);
            }
            finally
            {
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }

        public static void WithWindow(Action<UniDAWWindow, Song> body) => WithWindow(Song.CreateDefault(16), body);

        public static List<NoteEvent> Drain(ChipEngine e)
        {
            var l = new List<NoteEvent>();
            while (e.NoteEvents.TryDequeue(out var n)) l.Add(n);
            return l;
        }

        public static float[] Render(ChipEngine e, int frames)
        {
            var buf = new float[frames];
            e.Render(buf, 0, frames, 1);
            return buf;
        }
    }
}
