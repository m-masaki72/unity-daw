using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>キー早見表の 1 区画（見出しと「キー → 説明」の行）。</summary>
    public sealed class KeyHelpSection
    {
        public readonly string Title;
        /// <summary>この区画がいちばん関係する表示（null = どの表示でも）。</summary>
        public readonly PatternViewKind[] Views;
        public readonly (string keys, string desc)[] Rows;

        public KeyHelpSection(string title, PatternViewKind[] views, params (string keys, string desc)[] rows)
        {
            Title = title;
            Views = views;
            Rows = rows;
        }

        public bool IsFor(PatternViewKind view) => Views != null && Array.IndexOf(Views, view) >= 0;
    }

    /// <summary>キー早見表の中身（プリセットで変わる）と、検索・表示に合わせた並べ替え。UI 非依存。</summary>
    public static class KeyHelp
    {
        static readonly PatternViewKind[] TrackerStep = { PatternViewKind.Tracker, PatternViewKind.Step };
        static readonly PatternViewKind[] Piano = { PatternViewKind.PianoRoll };

        public static KeyHelpSection[] Sections(DawKeyPreset preset)
        {
            bool s1 = preset == DawKeyPreset.StudioOne;
            return new[]
            {
                new KeyHelpSection(Loc.T("再生・画面", "Playback & Layout"), null,
                    ("Space", Loc.T("再生 / 停止", "Play / stop")),
                    ("Enter", Loc.T("再生（再生開始位置から）", "Play (from the play start)")),
                    ("Shift+Space", Loc.T("カーソル行から再生", "Play from the cursor row")),
                    ("Num0 / Esc", Loc.T("停止", "Stop")),
                    ("Num .", Loc.T("先頭へ（再生開始位置も頭に）", "To start (also resets the play start)")),
                    ("Num /", Loc.T("サイクル（ループ）", "Cycle (loop)")),
                    ("Num *", Loc.T("録音", "Record")),
                    ("Num - / Num +", Loc.T("前 / 次の順序へ", "Previous / next order entry")),
                    ("Alt+C", Loc.T("メトロノーム", "Metronome")),
                    ("F1", Loc.T("この一覧", "This list")),
                    ("F3", Loc.T("ミキサー", "Mixer")),
                    ("Ctrl+Alt+E", Loc.T("下ゾーン", "Lower zone")),
                    ("Ctrl+Alt+A", Loc.T("アレンジ帯", "Arrangement strip")),
                    ("Ctrl+Alt+L / R", Loc.T("左 / 右ゾーン", "Left / right zone"))),
                new KeyHelpSection(Loc.T("トラッカー / ステップ", "Tracker / Step"), TrackerStep,
                    (Loc.T("Z〜M / Q〜P", "Z-M / Q-P"), Loc.T("ノート入力（2 段鍵盤）", "Note input (two-row keyboard)")),
                    ("1", Loc.T("ノートオフ", "Note off")),
                    ("Shift+1 (!)", Loc.T("「この音だけ」と楽器の変化点の切替", "Toggle \"this note only\" / instrument change point")),
                    ("Shift+[ ]", Loc.T("カーソルから次の変化点までの楽器を前後の番号へ（試聴）", "Previous / next instrument from the cursor to the next change point (preview)")),
                    ("Del", Loc.T("消去", "Clear")),
                    ("0-9 A-F", Loc.T("数値列（16 進）", "Number columns (hex)")),
                    ("0 1 2 3 4 A V F S …", Loc.T("Fx 列のエフェクト", "Effects in Fx columns")),
                    ("[ ]", Loc.T("オクターブ ±1", "Octave ±1")),
                    ("Tab", Loc.T("次のチャンネル", "Next channel")),
                    ("PgUp / PgDn", Loc.T("16 行ずつ移動", "Move 16 rows")),
                    ("Home / End", Loc.T("先頭 / 末尾の行", "First / last row")),
                    ("Ctrl+↑↓", Loc.T("半音移調（+Shift で 1 オクターブ）", "Transpose a semitone (+Shift: an octave)")),
                    ("Shift+矢印 / Ctrl+A", Loc.T("範囲選択 / 全選択（ドラッグ・Shift+クリックでも。Esc で解除）", "Select a range / all (also drag or Shift+click; Esc clears)")),
                    ("Ctrl+C / X / V", Loc.T("範囲（無ければトラック）のコピー / 切り取り / 貼り付け。ピアノロールと共有", "Copy / cut / paste the range (or the track); shared with the piano roll")),
                    ("Ctrl+I", Loc.T("補間（音量列・Fx 列の上下の値の間を直線で）", "Interpolate (straight line between values in volume / Fx columns)"))),
                new KeyHelpSection(Loc.T("ピアノロール", "Piano Roll"), Piano, PianoRows(s1)),
                new KeyHelpSection(Loc.T("順序表（どの表示でも）", "Order (in every view)"), null,
                    ("Alt+Ins", Loc.T("順序を追加", "Add order entry")),
                    ("Alt+Del", Loc.T("順序を外す", "Remove order entry")),
                    ("Alt+PgUp / PgDn", Loc.T("前後へ移動", "Move earlier / later")),
                    ("Alt+[ ]", Loc.T("パターン番号 ±1", "Pattern number ±1")),
                    ("Ctrl+Alt+↑↓", Loc.T("移調（+Shift で 1 オクターブ）", "Transpose (+Shift: an octave)")),
                    ("Ctrl+Alt+←→", Loc.T("Claude 候補の切替", "Switch Claude options"))),
                new KeyHelpSection(Loc.T("そのほか", "Other"), null,
                    (Loc.T(".mid をドロップ", "Drop a .mid"), Loc.T("MIDI のインポート", "Import MIDI")),
                    ("Edit > Shortcuts", Loc.T("再生・テンキー・F1 / F3・Alt+C・Ctrl+Alt+… はウィンドウ内のどこでも効く。ここで変更できる", "Playback, numpad, F1 / F3, Alt+C and Ctrl+Alt+… work anywhere in the window. Change them here"))),
            };
        }

        static (string, string)[] PianoRows(bool s1)
        {
            var rows = new List<(string, string)>
            {
                (Loc.T("ダブルクリック", "Double-click"), Loc.T("ノートの作成 / 削除", "Add / delete a note")),
                (Loc.T("ドラッグ", "Drag"), Loc.T("移動（Alt で複製）・右端で長さ", "Move (Alt copies), right edge for length")),
                (Loc.T("空き地をドラッグ", "Drag empty space"), Loc.T("範囲選択", "Select a range")),
                s1 ? ("1 / 4 / 5", Loc.T("矢印 / 消しゴム / ペイント", "Arrow / eraser / paint")) : ("1 / 5 / 8", Loc.T("選択 / 消しゴム / 鉛筆", "Select / eraser / pencil")),
                ("↑↓", Loc.T("移調（+Shift で 1 オクターブ）", "Transpose (+Shift: an octave)")),
                ("←→", Loc.T("前後のノート", "Previous / next note")),
                s1 ? ("Alt+←→", Loc.T("ナッジ", "Nudge")) : ("Ctrl+←→", Loc.T("ナッジ", "Nudge")),
                s1 ? ("D", Loc.T("複製", "Duplicate")) : ("Ctrl+D", Loc.T("複製", "Duplicate")),
            };
            if (s1) rows.Add(("Ctrl+D", Loc.T("選択解除", "Deselect")));
            rows.Add(("Ctrl+A", Loc.T("すべて選択", "Select all")));
            rows.Add(("Ctrl+C / X / V", Loc.T("コピー / 切り取り / 貼り付け", "Copy / cut / paste")));
            rows.Add(("Del", Loc.T("削除", "Delete")));
            rows.Add(("Shift+[ ]", Loc.T("選択した範囲の楽器を前後の番号へ（試聴）", "Previous / next instrument over the selection (preview)")));
            return rows.ToArray();
        }

        /// <summary>
        /// 表示する区画：いまの表示に関係する区画を先頭に、検索語（空白区切りの AND、大文字小文字を区別しない）に合う行だけ残す。
        /// 見出しが合えば、その区画の行はすべて残す。行が残らない区画は外す。
        /// </summary>
        public static List<KeyHelpSection> Arrange(KeyHelpSection[] all, PatternViewKind view, string query)
        {
            var words = (query ?? "").Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new List<KeyHelpSection>();
            foreach (var sec in all.OrderBy(x => x.IsFor(view) ? 0 : 1))
            {
                if (words.Length == 0 || Matches(sec.Title, words))
                {
                    result.Add(sec);
                    continue;
                }
                var rows = sec.Rows.Where(r => Matches(r.keys + " " + r.desc, words)).ToArray();
                if (rows.Length > 0) result.Add(new KeyHelpSection(sec.Title, sec.Views, rows));
            }
            return result;
        }

        static bool Matches(string text, string[] words) =>
            words.All(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>テキストにした一覧（ステータス表示・テスト用）。</summary>
        public static string Text(DawKeyPreset preset)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(Loc.T("キー操作（", "Key commands (")).Append(DawKeys.DisplayName(preset)).Append(Loc.T(" 準拠）\n", " layout)\n"));
            foreach (var sec in Sections(preset))
            {
                sb.Append('\n').Append(sec.Title).Append('\n');
                foreach (var (keys, desc) in sec.Rows) sb.Append(keys).Append(" : ").Append(desc).Append('\n');
            }
            return sb.ToString();
        }
    }
}
