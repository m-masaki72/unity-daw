using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>
    /// 小節コメント：カーソルの小節・チャンネルにメモを付け、直したら済みにする。
    /// コメントはパターンのデータなので、トラッカーでもピアノロールでも同じ場所に印が出る。
    /// まとめて Claude に直してもらうのは <see cref="ClaudeAssist.AddressComments"/>。
    /// </summary>
    public sealed class CommentCommands
    {
        readonly ComposerSession s;

        public CommentCommands(ComposerSession session) => s = session;

        ComposerState State => s.State;

        /// <summary>1 小節の行数（拍 × 4）。</summary>
        public static int RowsPerBar(Song song) => Math.Max(1, song != null ? song.rowsPerBeat : 4) * 4;

        /// <summary>カーソルのある小節（0 始まり）。</summary>
        public int CursorBar => s.Song == null ? 0 : State.cursorRow / RowsPerBar(s.Song);

        /// <summary>今のパターンのコメント（無ければ空）。</summary>
        public IReadOnlyList<BarComment> List => (IReadOnlyList<BarComment>)s.CurrentPattern?.comments ?? Array.Empty<BarComment>();

        /// <summary>まだ済んでいないコメントの数（今のパターン）。</summary>
        public int OpenCount => List.Count(c => c != null && !c.resolved);

        /// <summary>小節 bar・チャンネル ch に付いたコメント（済みを含む）。</summary>
        public static IEnumerable<BarComment> At(Pattern p, int bar, int ch) =>
            p?.comments == null ? Enumerable.Empty<BarComment>() : p.comments.Where(c => c != null && c.bar == bar && c.channel == ch);

        /// <summary>カーソルの小節・チャンネルにコメントを付ける。</summary>
        public bool Add(string text) => Add(s, State.patternIndex, CursorBar, State.cursorCh, text);

        /// <summary>パターン pattern の小節 bar・チャンネル ch にコメントを付ける。</summary>
        public static bool Add(ComposerSession s, int pattern, int bar, int ch, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0 || s.Song?.GetPattern(pattern) == null) return false;
            bool ok = false;
            s.ModifySong("Add Comment", song =>
            {
                song.patterns[pattern].comments.Add(new BarComment { bar = bar, channel = ch, text = text });
                ok = true;
            });
            return ok;
        }

        public void Remove(int index) => Change(index, "Delete Comment", (p, i) => p.comments.RemoveAt(i));

        /// <summary>済み / 未対応を切り替える。未対応に戻すと Claude のひとことは消す。</summary>
        public void SetResolved(int index, bool resolved) => Change(index, resolved ? "Resolve Comment" : "Reopen Comment", (p, i) =>
        {
            p.comments[i].resolved = resolved;
            if (!resolved) p.comments[i].reply = "";
        });

        public void SetText(int index, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            Change(index, "Edit Comment", (p, i) => p.comments[i].text = text);
        }

        void Change(int index, string undo, Action<Pattern, int> change)
        {
            var p = s.CurrentPattern;
            if (p?.comments == null || index < 0 || index >= p.comments.Count) return;
            s.ModifyPattern(undo, x => change(x, index));
        }

        /// <summary>コメントの小節の頭・チャンネルへカーソルを移す。</summary>
        public void Jump(int index)
        {
            var list = List;
            if (index < 0 || index >= list.Count || list[index] == null) return;
            var c = list[index];
            s.SetCursor(c.bar * RowsPerBar(s.Song), c.channel, 0);
        }

        /// <summary>コメント欄に書き込みたい（UI が次の更新で入力欄にフォーカスし、false に戻す）。</summary>
        public bool FocusRequested { get; set; }

        /// <summary>小節 bar・チャンネル ch にコメントを書く：カーソルを移し、Assist タブのコメント欄を開く。</summary>
        public void RequestWrite(int bar, int ch)
        {
            if (s.Song == null) return;
            FocusRequested = true;
            s.SetCursor(Math.Max(0, bar) * RowsPerBar(s.Song), ch, 0);
            s.ShowRightTab(RightTab.Assist);
        }

        /// <summary>「小節 3・Pulse1」のような場所の名前（小節は 1 始まりで見せる）。</summary>
        public static string Where(Song song, int bar, int ch) =>
            Loc.T($"小節 {bar + 1}・{(song != null && ch >= 0 && ch < song.Channels ? song.ChannelName(ch) : "ch" + ch)}",
                $"Bar {bar + 1} · {(song != null && ch >= 0 && ch < song.Channels ? song.ChannelName(ch) : "ch" + ch)}");
    }
}
