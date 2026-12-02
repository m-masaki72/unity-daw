using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>ピアノロールの表示：音域の決定・鍵盤・グリッドとノートの描画。</summary>
    public partial class PianoRollView
    {
        public void Refresh()
        {
            var p = ctx.State.CurrentPattern;
            if (p == null) return;
            int ch = ctx.State.cursorCh;
            for (int c = 0; c < chButtons.Length; c++) chButtons[c].Active = c == ch;
            ctx.ShowRole(roleChip, ch);
            toolSeg.SetIndex((int)ctx.State.rollTool);

            // 表示する音域：ノイズは 0..15、それ以外は C2..C6 を基本に中身が収まるよう広げる
            bool noise = IsNoise;
            if (noise)
            {
                lo = 0;
                hi = Roll.MaxPitch;
            }
            else
            {
                lo = DefaultLo;
                hi = DefaultHi;
                foreach (var c in p.tracks[ch].cells)
                {
                    if (!c.HasNote) continue;
                    lo = Math.Min(lo, c.note - 2);
                    hi = Math.Max(hi, c.note + 2);
                }
                lo = Math.Max(NoteText.MinNote, lo);
                hi = Math.Min(NoteText.MaxNote, hi);
            }

            int tl = p.TrackLength(ch);
            int sel = Roll.Selection.Count;
            info.text = (tl < p.length ? $"poly {tl}/{p.length}   " : "") + (sel > 0 ? Loc.T($"{sel} 選択", $"{sel} selected") : "");

            string labels = IsDpcm ? string.Join("|", ctx.State.song.samples.Select(x => x?.name)) : null;
            if (keysBuilt != (lo, hi, noise, labels, RowH)) RebuildKeys(noise, labels);
            canvas.style.width = p.length * CellW;
            canvas.style.height = (hi - lo + 1) * RowH;
            cursorCol.style.width = CellW;
            PlaceOverlay(cursorCol, ctx.State.cursorRow, p.length);
            PlaceOverlay(startLine, ctx.State.ShownStartRow, p.length);
            ruler.style.width = p.length * CellW;
            ruler.MarkDirtyRepaint();
            aiLane.MarkDirtyRepaint();
            UpdatePlayhead();
            canvas.MarkDirtyRepaint();
            lane.Refresh();
            if (lastReveal != ctx.State.revealSerial)
            {
                lastReveal = ctx.State.revealSerial;
                int row = ctx.State.cursorRow;
                // 縦はカーソル以降で最初の音（無ければ手前の音）の高さへ。キャンバスの大きさが決まってから動かす
                int pitch = -1;
                var cells = p.tracks[ch].cells;
                for (int r = Math.Min(row, tl - 1); r < tl && pitch < 0; r++) if (r >= 0 && cells[r].HasNote) pitch = cells[r].note;
                for (int r = Math.Min(row, tl) - 1; r >= 0 && pitch < 0; r--) if (cells[r].HasNote) pitch = cells[r].note;
                scroll.schedule.Execute(() => Reveal(row, noise ? -1 : pitch));
            }
        }

        int lastReveal;

        /// <summary>行 row を左寄りに、音 pitch（-1 なら縦はそのまま）を縦の中央に見せる。</summary>
        void Reveal(int row, int pitch)
        {
            var vp = scroll.contentViewport.layout;
            if (float.IsNaN(vp.width) || vp.width <= 0) return;
            var off = scroll.scrollOffset;
            float x = row * CellW;
            if (x < off.x || x > off.x + vp.width - CellW * 2) off.x = Mathf.Max(0f, x - CellW * 2);
            if (pitch >= lo && pitch <= hi) off.y = Mathf.Max(0f, YOf(pitch) - vp.height * 0.5f);
            scroll.scrollOffset = off;
        }

        void RebuildKeys(bool noise, string labels)
        {
            keysBuilt = (lo, hi, noise, labels, RowH);
            keys.Clear();
            for (int n = hi; n >= lo; n--)
            {
                var l = new Label(KeyLabel(n));
                l.style.height = RowH;
                l.style.fontSize = Mathf.Min(9f, RowH - 1f);
                l.style.paddingTop = l.style.paddingBottom = 0;
                l.style.unityTextAlign = TextAnchor.MiddleRight;
                l.style.color = !noise && NoteText.IsBlackKey(n) ? new Color(0.55f, 0.55f, 0.55f) : new Color(0.85f, 0.85f, 0.85f);
                int pitch = n;
                l.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 0) Roll.Preview(pitch);
                    ctx.FocusMain();
                    e.StopPropagation();
                });
                keys.Add(l);
            }
        }

        public void UpdatePlayhead()
        {
            int row = ctx.Transport.PlayheadRow;
            PlaceOverlay(playhead, row, ctx.State.CurrentPattern?.length ?? 0);
            if (ctx.State.follow && ctx.Transport.IsPlaying && row >= 0) FollowRow(row);
        }

        /// <summary>再生追従：再生位置が見えている幅から出たら、そこが左端に来るようにめくる。</summary>
        void FollowRow(int row)
        {
            float vw = scroll.contentViewport.layout.width;
            if (float.IsNaN(vw) || vw <= 0) return;
            float x = row * CellW, off = scroll.scrollOffset.x;
            if (x >= off && x <= off + vw - CellW * 2) return;
            scroll.scrollOffset = new Vector2(x, scroll.scrollOffset.y);
        }

        void PlaceOverlay(VisualElement e, int row, int len)
        {
            bool show = row >= 0 && row < len;
            e.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) e.style.left = row * CellW;
        }

        static readonly Color StartColor = new Color(0.4f, 1f, 0.6f);

        /// <summary>ルーラー：拍の目盛り・小節番号と、再生開始位置の三角。</summary>
        void DrawRuler(MeshGenerationContext mgc)
        {
            var song = ctx.State.song;
            var pat = ctx.State.CurrentPattern;
            if (song == null || pat == null) return;
            var p = mgc.painter2D;
            float h = ruler.contentRect.height - (aiLane.Shown ? AiRangeLane.Height : 0f);
            int rpb = song.BeatRows, bar = rpb * 4;
            p.lineWidth = 1f;
            for (int r = 0; r <= pat.length; r += rpb)
            {
                float x = r * CellW + 0.5f;
                bool isBar = r % bar == 0;
                p.Line(new Vector2(x, isBar ? 2f : h * 0.6f), new Vector2(x, h), new Color(1f, 1f, 1f, isBar ? 0.4f : 0.18f));
                if (isBar && r < pat.length) mgc.DrawText((r / bar + 1).ToString(), new Vector2(x + 2f, 1f), 9f, new Color(0.75f, 0.75f, 0.82f));
            }
            DrawBarMarks(mgc, p, pat, bar, h);
            if (rulerHover >= 0f && rulerPointer < 0)
            {
                int hr = Mathf.FloorToInt(rulerHover / CellW);
                if (hr >= 0 && hr < pat.length)
                {
                    float hx = hr * CellW + 0.5f;
                    p.Line(new Vector2(hx, 0f), new Vector2(hx, h), AiRangeDrag.PlayHover);
                    p.fillColor = AiRangeDrag.PlayHover;
                    p.BeginPath();
                    p.MoveTo(new Vector2(hx, 1f));
                    p.LineTo(new Vector2(hx + 7f, h * 0.5f));
                    p.LineTo(new Vector2(hx, h - 1f));
                    p.ClosePath();
                    p.Fill();
                }
            }
            int s = ctx.State.ShownStartRow;
            if (s < 0 || s >= pat.length) return;
            float sx = s * CellW;
            p.fillColor = StartColor;
            p.BeginPath();
            p.MoveTo(new Vector2(sx, 1f));
            p.LineTo(new Vector2(sx + 9f, h * 0.5f));
            p.LineTo(new Vector2(sx, h - 1f));
            p.ClosePath();
            p.Fill();
        }

        float YOf(int pitch) => (hi - pitch) * RowH;

        void Draw(MeshGenerationContext mgc)
        {
            var song = ctx.State.song;
            var pat = ctx.State.CurrentPattern;
            if (song == null || pat == null) return;
            var p = mgc.painter2D;
            int ch = ctx.State.cursorCh;
            bool noise = IsNoise;
            int len = pat.length, tl = pat.TrackLength(ch);
            int rpb = song.BeatRows;
            float width = len * CellW, height = (hi - lo + 1) * RowH;

            // 背景（黒鍵の段を暗く、C の段に線）。キーがあればスケール外を暗く・主音を明るく
            var key = song.Key;
            bool scaled = !noise && !key.IsChromatic;
            for (int n = lo; n <= hi; n++)
            {
                bool black = !noise && NoteText.IsBlackKey(n);
                Color bg = black ? new Color(0.13f, 0.13f, 0.15f) : new Color(0.18f, 0.18f, 0.2f);
                if (scaled)
                    bg = !key.Contains(n) ? new Color(0.1f, 0.1f, 0.115f)
                        : Scale.Pc(n - key.root) == 0 ? new Color(0.22f, 0.21f, 0.26f) : new Color(0.18f, 0.18f, 0.2f);
                p.FillRect(0, YOf(n), width, RowH, bg);
                if (!noise && n % 12 == 0) p.FillRect(0, YOf(n) + RowH - 1, width, 1, new Color(0.3f, 0.3f, 0.34f));
            }
            // コード進行：区間ごとに構成音の段を色付けし、区切りに線
            if (!noise)
            {
                var chords = ChordProgression.Parse(pat.chords, key, out _);
                for (int i = 0; i < chords.Count; i++)
                {
                    int s = ChordProgression.StartRow(i, chords.Count, len), e = ChordProgression.StartRow(i + 1, chords.Count, len);
                    for (int n = lo; n <= hi; n++)
                        if (chords[i].ContainsPc(n))
                            p.FillRect(s * CellW, YOf(n), (e - s) * CellW, RowH,
                                Scale.Pc(n - chords[i].root) == 0 ? new Color(0.35f, 0.6f, 1f, 0.16f) : new Color(0.35f, 0.6f, 1f, 0.08f));
                    if (i > 0) p.FillRect(s * CellW - 1, 0, 2, height, new Color(0.45f, 0.65f, 1f, 0.5f));
                }
            }
            // 縦線（拍は濃く）とポリメーターの折り返し部分
            for (int r = 0; r <= len; r++)
                p.FillRect(r * CellW, 0, 1, height, r % rpb == 0 ? new Color(0.38f, 0.38f, 0.42f) : new Color(0.24f, 0.24f, 0.27f));
            if (tl < len) p.FillRect(tl * CellW, 0, (len - tl) * CellW, height, new Color(0f, 0f, 0f, 0.3f));
            DrawBarTints(p, pat, ch, rpb * 4, height);
            if (tl <= 0) return;

            // ノート：ドラッグ中は移動・長さ変更後の姿を描く。折り返し部分は薄く繰り返す
            var notes = preview ?? Roll.Notes();
            var selected = previewSelection ?? Roll.Selection;
            var track = pat.tracks[ch];
            int focus = ctx.State.focusInstrument;
            for (int offset = 0; offset < len; offset += tl)
            {
                int prevInst = -1;
                foreach (var n in notes)
                {
                    int from = n.start + offset;
                    if (from >= len) continue;
                    int to = Math.Min(len, n.End + offset);
                    // ノートの色はその場所で鳴る楽器の色（ドラッグ中は移動先の楽器）
                    int at = Math.Max(0, Math.Min(tl - 1, n.start));
                    int inst = n.cell.instrument >= 0 && (n.cell.instrumentOnce || !song.IsPitched(ch)) ? n.cell.instrument : InstrumentPlace.PlaceAt(track, at);
                    var col = InstrumentColors.Of(song, ch, inst);
                    // 楽器の帯で強調中なら、ほかの楽器の音符は暗く
                    if (focus >= 0 && inst != focus) col = Color.Lerp(col, new Color(0.17f, 0.17f, 0.19f), 0.75f);
                    DrawNote(p, from, to, n, col, offset > 0, selected.Contains(n.start), HardwareWarning.Any(song, ch, n.cell));
                    // 楽器が替わるノートにだけ楽器名（幅があれば）
                    bool changed = inst != prevInst;
                    prevInst = inst;
                    if (changed && offset == 0 && inst >= 0 && n.pitch >= lo && n.pitch <= hi)
                    {
                        string name = CellLaneView.Clip(song.GetInstrument(inst)?.name, (to - from) * CellW - 10f);
                        if (name.Length > 0) mgc.DrawText(name, new Vector2(from * CellW + 5f, YOf(n.pitch)), 8f, new Color(0f, 0f, 0f, 0.75f));
                    }
                }
            }
            DrawAiDiff(p, ch);
        }

        void DrawNote(Painter2D p, int from, int to, RollNote n, Color col, bool ghost, bool selected, bool warn)
        {
            if (n.pitch < lo || n.pitch > hi) return;
            float y = YOf(n.pitch) + 1;
            float x = from * CellW + 1;
            float wd = (to - from) * CellW - 2;
            float ht = RowH - 2;
            float vol = (n.cell.volume >= 0 ? n.cell.volume : 15) / 15f;
            if (selected) p.FillRect(x - 1, y - 1, wd + 2, ht + 2, new Color(1f, 1f, 1f, ghost ? 0.4f : 0.95f));
            var c = selected ? Color.Lerp(col, Color.white, 0.35f) : col;
            c.a = (ghost ? 0.4f : 1f) * (0.45f + 0.55f * vol);
            p.FillRect(x, y, wd, ht, c);
            p.FillRect(x, y, 3, ht, new Color(1f, 1f, 1f, 0.6f)); // 発音位置
            if (!n.cell.fx1.IsEmpty || !n.cell.fx2.IsEmpty) p.FillRect(x + wd - 4, y + 1, 3, 3, new Color(1f, 1f, 1f, 0.9f)); // エフェクト付き
            if (warn) // 実機で思った通りに鳴らない：橙の枠
            {
                var w = new Color(1f, 0.55f, 0.2f, ghost ? 0.5f : 1f);
                p.FillRect(x, y, wd, 1, w);
                p.FillRect(x, y + ht - 1, wd, 1, w);
                p.FillRect(x + wd - 1, y, 1, ht, w);
            }
        }
    }
}
