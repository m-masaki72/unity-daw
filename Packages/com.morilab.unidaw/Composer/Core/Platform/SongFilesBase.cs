using System;
using System.Collections.Generic;
using UniDAW.Midi;
using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>
    /// <see cref="ISongFiles"/> の共通の流れ（取り込み・書き出し・複製）。ホストごとの違いは
    /// ファイルの選び方（<see cref="PickImportFile"/> / <see cref="PickExportPath"/> / <see cref="PickExportFolder"/>）と
    /// 曲の保存先（<see cref="Store"/>）だけを実装する。中身の読み書きは <see cref="SongIO"/>。
    /// </summary>
    public abstract class SongFilesBase : ISongFiles
    {
        protected readonly ComposerSession s;

        protected SongFilesBase(ComposerSession session) => s = session;

        // ---- ホストごとに実装する

        public abstract IReadOnlyList<SongEntry> ListSongs();
        public abstract void Open(string id);
        public abstract string IdOf(Song song);
        public virtual bool CanReveal => false;
        public virtual void Reveal(Song song) { }
        public abstract void NewSong();
        public abstract void OpenSong();
        public abstract void OpenSamples();
        public virtual bool CanExportVideo => false;
        public virtual void ExportVideo(VideoOptions options) { }

        /// <summary>取り込むファイルを選ばせ、選ばれたら <paramref name="picked"/> を呼ぶ（その場でも後でもよい）。</summary>
        /// <param name="title">ダイアログの見出し。</param>
        /// <param name="what">ファイルの種類の説明（見つからないときの案内に使う）。</param>
        /// <param name="exts">拡張子（「.mid」のようにドット付き）。</param>
        protected abstract void PickImportFile(string title, string what, string[] exts, Action<string> picked);

        /// <summary>取り込んだ・複製した曲を保存する。保存した曲（既存の曲に上書きしたらその曲）を返す。やめたら null。</summary>
        protected abstract Song Store(Song song, string suggestedName, string title);

        /// <summary>書き出し先のファイルを決め、決まったら <paramref name="picked"/> を呼ぶ（その場でも後でもよい。やめたら呼ばない）。</summary>
        protected abstract void PickExportPath(string title, string baseName, string ext, Action<string> picked);

        /// <summary>書き出し先のフォルダを決め、決まったら <paramref name="picked"/> を呼ぶ（やめたら呼ばない）。</summary>
        protected abstract void PickExportFolder(string title, string baseName, Action<string> picked);

        /// <summary>失敗を知らせる。</summary>
        protected virtual void ReportError(string message) => s.Notify(message);

        /// <summary>時間のかかる処理を進捗表示つきで実行する。</summary>
        protected virtual void RunWithProgress(string text, Action work) => work();

        /// <summary>曲を画面に出す。</summary>
        protected virtual void Show(Song song) => s.SetSong(song);

        // ---- 共通の流れ

        public void ImportMidi(VoiceAssignMode mode) =>
            PickImportFile("Import MIDI", Loc.T("MIDI ファイル（.mid）", "MIDI file (.mid)"), new[] { ".mid", ".midi" }, p => ImportMidiFrom(p, mode));

        public void ImportMidiFrom(string path, VoiceAssignMode mode) =>
            Import(path, Loc.T("MIDI の読み込みに失敗しましたわ… ", "Failed to read the MIDI file… "), () =>
            {
                var song = SongIO.ImportMidi(path, new MidiImportOptions { mode = mode }, out var report);
                return (song, $"{report.patterns} patterns, dropped {report.droppedNotes}");
            });

        public void ImportFamiTracker() =>
            PickImportFile("Import FamiTracker Text", Loc.T("FamiTracker の Export text（.txt）", "FamiTracker Export text (.txt)"), new[] { ".txt" }, path =>
                Import(path, Loc.T("FamiTracker テキストの読み込みに失敗しましたわ… ", "Failed to read the FamiTracker text… "), () =>
                {
                    var song = SongIO.ImportFamiTracker(path, out var report);
                    return (song, report.ToString());
                }));

        public void ImportDpcmSample() =>
            PickImportFile("Import DPCM Sample", Loc.T("WAV ファイル（.wav）", "WAV file (.wav)"), new[] { ".wav" }, path =>
            {
                try
                {
                    var smp = Dpcm.FromWav(System.IO.File.ReadAllBytes(path), System.IO.Path.GetFileNameWithoutExtension(path));
                    s.AddSample(smp);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    ReportError(Loc.T("WAV の読み込みに失敗しましたわ… ", "Failed to read the WAV file… ") + ex.Message);
                }
            });

        void Import(string path, string failure, Func<(Song song, string report)> read)
        {
            try
            {
                var (song, report) = read();
                var stored = Store(song, song.name, "Save Imported Song");
                if (stored == null)
                {
                    UnityEngine.Object.DestroyImmediate(song);
                    return;
                }
                Show(stored);
                Debug.Log($"[UniDAW] import {System.IO.Path.GetFileName(path)}: {report}");
                s.Notify(Loc.T("インポート完了: ", "Imported: ") + report);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                ReportError(failure + ex.Message);
            }
        }

        public void ExportWav() => Export("Export WAV", ".wav", "WAV", (song, path) => SongIO.ExportWav(song, path));

        public void ExportMidi() => Export("Export MIDI", ".mid", "MIDI", SongIO.ExportMidi);

        public void ExportFamiTracker() => Export("Export FamiTracker Text", ".txt", Loc.T("FamiTracker テキスト", "FamiTracker text"), (song, path) =>
        {
            var report = SongIO.ExportFamiTracker(song, path);
            Debug.Log($"[UniDAW] export {System.IO.Path.GetFileName(path)}: {report}");
        }, true);

        public void ExportNsf() => Export("Export NSF", ".nsf", "NSF", (song, path) =>
        {
            var report = SongIO.ExportNsf(song, path);
            Debug.Log($"[UniDAW] export {System.IO.Path.GetFileName(path)}: {report}");
        }, true);

        /// <summary>実機にない鳴らし方を使う曲は NSF・FamiTracker に書き出せない（音程が壊れる）。</summary>
        public static string HardwareExportBlock(Song song) => song != null && song.HasFreeVoices()
            ? Loc.T("楽器の波形の指定でチャンネルの種類を替えているので、NSF・FamiTracker には書き出せませんわ（曲の「FC 実機準拠」をオンにすると、波形メモリのチャンネルだけに効かせて書き出せます）",
                "Instruments change the channel's waveform, so this song cannot be exported to NSF / FamiTracker (turn on FC hardware in the song settings to keep it on wavetable channels only)")
            : null;

        void Export(string title, string ext, string what, Action<Song, string> write, bool hardware = false)
        {
            var song = s.Song;
            if (song == null) return;
            var block = hardware ? HardwareExportBlock(song) : null;
            if (block != null) { s.Notify(block); return; }
            PickExportPath(title, SongIO.BaseName(song), ext, path =>
            {
                if (string.IsNullOrEmpty(path)) return;
                try
                {
                    RunWithProgress(Loc.T($"{what} を書き出しています…", $"Exporting {what}…"), () => write(song, path));
                    s.Notify(Loc.T($"{what} を書き出しましたわ: {path}", $"Exported {what}: {path}"));
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    ReportError(Loc.T($"{what} を書き出せませんでしたわ… ", $"Could not export {what}… ") + ex.Message);
                }
            });
        }

        public void ExportStems()
        {
            var song = s.Song;
            if (song == null) return;
            var baseName = SongIO.BaseName(song);
            PickExportFolder(Loc.T("Export Stems（チャンネル別 WAV）", "Export Stems (WAV per channel)"), baseName, dir =>
            {
                if (string.IsNullOrEmpty(dir)) return;
                try
                {
                    string[] paths = null;
                    RunWithProgress(Loc.T("ステムを書き出しています…", "Exporting stems…"), () => paths = SongIO.ExportStems(song, dir, baseName));
                    s.Notify(Loc.T($"ステムを {paths.Length} 本書き出しましたわ: {dir}", $"Exported {paths.Length} stems: {dir}"));
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    ReportError(Loc.T("ステムを書き出せませんでしたわ… ", "Could not export the stems… ") + ex.Message);
                }
            });
        }

        /// <summary>今の曲を別の曲として複製して開く（読み取り専用の曲を編集できるようにする）。</summary>
        public void MakeEditableCopy()
        {
            if (s.Song == null) return;
            var copy = SongIO.Clone(s.Song);
            var stored = Store(copy, SongIO.BaseName(s.Song) + " copy", "Editable Copy");
            if (stored == null) UnityEngine.Object.DestroyImmediate(copy);
            else Show(stored);
        }
    }
}
