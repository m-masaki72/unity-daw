using System;
using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>パターンの見え方（int としてシリアライズされるので値は固定）。Step はステップ表示の撤去（0.115.0）以前に保存された値の読み込み用で、トラッカーに読み替える。</summary>
    public enum PatternViewKind { Tracker = 0, Step = 1, PianoRoll = 2 }

    /// <summary>ピアノロールのツール（int としてシリアライズされるので値は固定）。</summary>
    public enum RollTool { Select = 0, Draw = 1, Erase = 2 }

    /// <summary>下ゾーン（Cubase の Lower Zone）のタブ（int としてシリアライズされるので値は固定）。Arrange は上部の帯に移った（読み込み時は Mixer に読み替え）。</summary>
    /// <summary>下ゾーンのタブ。Assist（右ゾーンへ移動）と Arrange（上部の帯）は以前の版で保存された値の読み込み用。</summary>
    public enum LowerTab { Mixer, Instrument, Master }

    /// <summary>右ゾーンのタブ。</summary>
    public enum RightTab { Inspector = 0, Assist = 1, Tools = 2 }

    /// <summary>
    /// コンポーザーの編集状態（ウィンドウにシリアライズされ、ドメインリロードを越えて残る）。
    /// 純粋なデータで、変更は <see cref="ComposerSession"/> 経由で行う。
    /// </summary>
    [Serializable]
    public class ComposerState
    {
        /// <summary>トラッカーでカーソルが乗る列数（Note Ins Vol FxT FxP FxT FxP）。</summary>
        public const int TrackerColumns = 7;
        public const int MaxOctave = 8, MaxEditStep = 16;

        public Song song;
        /// <summary>曲のチャンネル数（曲が無ければ本体の 4）。</summary>
        public int Channels => song?.Channels ?? Song.BaseChannels;
        public ChannelKind Kind(int ch) => song?.Kind(ch) ?? Song.BaseKind(ch);
        public string ChannelName(int ch) => song?.ChannelName(ch) ?? $"Ch {ch + 1}";
        public string[] ChannelNameList() => song?.ChannelNameList() ?? new string[0];
        public int patternIndex;
        public int orderIndex;
        public int cursorRow;
        /// <summary>
        /// 再生開始位置 =（順序表のどのエントリ <see cref="startOrder"/>、そのパターン <see cref="startPattern"/>、何行目 <see cref="startRow"/>）。
        /// startOrder が -1 なら曲に並べていないパターン上の位置。順序表を編集してエントリのパターンが変わったら無効（曲は選択位置の頭から）。
        /// </summary>
        public int startRow;
        public int startPattern;
        int startOrderIndex = -1;
        /// <summary>開始位置のエントリの ID（<see cref="Song.orderIds"/>）。Undo で順序表が戻っても同じエントリを探し直せる。</summary>
        public int startOrderId = -1;

        /// <summary>開始位置のエントリの位置（曲に並べていないなら -1）。代入すると ID も付け直す。</summary>
        public int startOrder
        {
            get => startOrderIndex;
            set
            {
                startOrderIndex = value;
                startOrderId = value >= 0 && song != null ? song.OrderId(value) : -1;
            }
        }

        /// <summary>開始位置を置く。</summary>
        public void SetStart(int order, int pattern, int row)
        {
            startOrder = order;
            startPattern = pattern;
            startRow = Math.Max(0, row);
        }

        // ---- 順序表の編集に開始位置を付いて行かせる（印は置いたエントリに貼り付く） ----

        /// <summary>順序表の <paramref name="at"/> にエントリが入った後に呼ぶ。</summary>
        public void OnOrderInserted(int at)
        {
            if (startOrder >= at) startOrder++;
            // 曲に並べていないパターンの印は、そのパターンが並んだらそのエントリに付く
            else if (startOrder < 0 && song != null && at < song.order.Count && song.order[at] == startPattern) startOrder = at;
        }

        /// <summary>順序表の <paramref name="at"/> のエントリが外れた後に呼ぶ。印のエントリなら詰めて入ったエントリ（最後なら一つ前）の頭へ。</summary>
        public void OnOrderRemoved(int at)
        {
            if (startOrder < 0 || song == null || song.order.Count == 0) return;
            if (startOrder > at) startOrder--;
            else if (startOrder == at)
            {
                int o = Math.Min(at, song.order.Count - 1);
                SetStart(o, song.order[o], 0);
            }
        }

        /// <summary>エントリが <paramref name="from"/> から <paramref name="to"/>（取り除いた後の位置）へ移った後に呼ぶ。</summary>
        public void OnOrderMoved(int from, int to)
        {
            if (startOrder < 0) return;
            if (startOrder == from) { startOrder = to; return; }
            if (startOrder > from) startOrder--;
            if (startOrder >= to) startOrder++;
        }

        /// <summary>エントリ <paramref name="at"/> のパターンが差し替わった後に呼ぶ。印はそのエントリに残す（はみ出す行なら頭へ）。</summary>
        public void OnOrderPatternChanged(int at)
        {
            if (song == null || startOrder != at || at >= song.order.Count) return;
            startPattern = song.order[at];
            var p = song.GetPattern(startPattern);
            if (p == null || startRow >= p.length) startRow = 0;
        }

        /// <summary>
        /// Undo などで順序表が変わったら、印を置いたエントリを ID で探し直す（パターンが戻っていれば付いて行く）。
        /// エントリ自体が無くなったときだけ、同じパターンのいちばん近いエントリへ付け直す。
        /// </summary>
        public void ReanchorStart()
        {
            if (song == null || startOrder < 0) return;
            int at = song.OrderIndexOfId(startOrderId);
            if (at >= 0)
            {
                startOrderIndex = at;
                if (song.order[at] != startPattern)
                {
                    startPattern = song.order[at];
                    var p = song.GetPattern(startPattern);
                    if (p == null || startRow >= p.length) startRow = 0;
                }
                return;
            }
            if (StartInSong) { startOrder = startOrder; return; }
            int best = -1;
            for (int i = 0; i < song.order.Count; i++)
                if (song.order[i] == startPattern && (best < 0 || Math.Abs(i - startOrder) < Math.Abs(best - startOrder))) best = i;
            if (best >= 0) startOrder = best;
        }

        /// <summary>開始位置が順序表の今のエントリを指しているか（曲の再生をそこから始められるか）。</summary>
        public bool StartInSong => song != null && startOrder >= 0 && startOrder < song.order.Count && song.order[startOrder] == startPattern;

        /// <summary>今表示しているパターン・エントリの位置（順序表のエントリ。曲に並べていない表示なら -1）。</summary>
        public int ViewOrder => song == null ? -1
            : orderIndex >= 0 && orderIndex < song.order.Count && song.order[orderIndex] == patternIndex ? orderIndex
            : song.order.IndexOf(patternIndex);

        /// <summary>
        /// 今の表示で開始位置の印を出す行（別のアレンジメント・パターンの位置なら -1）。
        /// 同じパターンが順序表に何度も出ても、置いたエントリのときだけ出す。
        /// </summary>
        public int ShownStartRow
        {
            get
            {
                var p = CurrentPattern;
                if (p == null || startPattern != patternIndex || startRow >= p.length) return -1;
                if (startOrder < 0) return startRow;
                return StartInSong && startOrder == ViewOrder ? startRow : -1;
            }
        }
        public int cursorCh;

        /// <summary>範囲選択の起点（-1 = 選択なし）。範囲は起点からカーソルまでの行 × チャンネル。</summary>
        [NonSerialized] public int selRow = -1, selCh = -1;

        public bool HasSelection => selRow >= 0;

        /// <summary>選択範囲（選択が無ければカーソルのセル）。両端を含む。</summary>
        public (int row0, int row1, int ch0, int ch1) SelectionRect => HasSelection
            ? (Math.Min(selRow, cursorRow), Math.Max(selRow, cursorRow), Math.Min(selCh, cursorCh), Math.Max(selCh, cursorCh))
            : (cursorRow, cursorRow, cursorCh, cursorCh);

        public bool InSelection(int row, int ch)
        {
            if (!HasSelection) return false;
            var (r0, r1, c0, c1) = SelectionRect;
            return row >= r0 && row <= r1 && ch >= c0 && ch <= c1;
        }
        public int cursorCol;
        public int octave = 4;
        public int editStep = 1;
        public PatternViewKind view;
        public bool follow = true;
        /// <summary>ピアノロールの横（1 行の幅）・縦（1 音の高さ）の倍率。</summary>
        public float rollZoomX = 1f, rollZoomY = 1f;
        /// <summary>DAW のサイクル（ループ）。オン = パターンをループ再生、オフ = 順序表に沿って曲を再生。</summary>
        public bool loop = true;
        public RollTool rollTool;
        public bool recording;
        /// <summary>メトロノーム（再生中に拍のクリック）。</summary>
        public bool metronome;
        /// <summary>録音オンで再生を始めるとき 1 小節のプリカウントを入れる。</summary>
        public bool countIn = true;
        /// <summary>動画書き出しで曲名とクレジットを重ねる。</summary>
        public bool videoOverlay = true;
        /// <summary>動画書き出しを再生開始位置のエントリ〜選択中のエントリだけにする。</summary>
        public bool videoRange;
        /// <summary>アレンジ表示の横幅（1 行あたりのピクセル）。</summary>
        public float arrangeZoom = 3f;
        public const float MinArrangeZoom = 0.5f, MaxArrangeZoom = 16f;
        /// <summary>下ゾーン（ミキサー / 楽器エディタ）を開いているか。</summary>
        public bool lowerOpen = true;
        public LowerTab lowerTab;
        public RightTab rightTab;
        /// <summary>キー操作の一覧（F1）を重ねて表示中か。保存しない。</summary>
        [NonSerialized] public bool keyHelpOpen;
        /// <summary>「カーソルの場所を見せて」の合図。増えたら各表示がカーソルまでスクロールする（<see cref="ComposerSession.FocusAt"/>）。</summary>
        [NonSerialized] public int revealSerial;
        /// <summary>強調する楽器（-1 = なし）。ピアノロール・トラッカーでほかの楽器の音符を薄くする。曲には保存しない。</summary>
        [NonSerialized] public int focusInstrument = -1;
        /// <summary>楽器のソロ（-1 = なし）とミュート。再生だけに効き、曲には保存しない。</summary>
        [NonSerialized] public int soloInstrument = -1;
        [NonSerialized] public System.Collections.Generic.HashSet<int> mutedInstruments = new System.Collections.Generic.HashSet<int>();
        /// <summary>左（パターン一覧）・右（インスペクター）パネルの開閉と、ドラッグで決めた大きさ。</summary>
        public bool leftOpen = true, rightOpen = true;
        public float leftWidth = 150f, rightWidth = 300f, lowerHeight = 230f;
        public const float MinSideWidth = 120f, MaxSideWidth = 480f, MinLowerHeight = 90f, MaxLowerHeight = 600f;
        /// <summary>上部のアレンジ帯の開閉と高さ。</summary>
        public bool bandOpen = true;
        public float bandHeight = 120f;
        public const float MinBandHeight = 60f, MaxBandHeight = 360f;
        /// <summary>楽器エディタで編集中のマクロ。</summary>
        public MacroKind macro;
        /// <summary>入力支援：伴奏の型・メロディ提案の長さ / ばらつき / 乱数の種。</summary>
        public BassStyle assistBass = BassStyle.Octave;
        public ChordStyle assistChord = ChordStyle.Arpeggio;
        public DrumStyle assistDrums = DrumStyle.Basic;
        public bool assistFill = true;
        public int assistRows = 16;
        public float assistTemperature = 1f;
        public int assistSeed;
        /// <summary>Assist の「できること」（<see cref="AiAction.All"/> の添字）。対象はここから決まる。</summary>
        public int aiAction;

        /// <summary>
        /// 今の対象（<see cref="aiAction"/> の対象）。代入すると、今の操作がその対象のものならそのまま、違えば対象の最初の操作に替わる。
        /// </summary>
        public AiTarget aiTarget
        {
            get => AiAction.All[Mathf.Clamp(aiAction, 0, AiAction.All.Length - 1)].target;
            set => aiAction = AiAction.Find(value, aiAction);
        }
        public int aiModel;
        public string aiPrompt = "";
        /// <summary>Claude に書き換えさせないチャンネル（ビット）と小節（"1, 3-4"、パターン内の 1 始まり）。</summary>
        public int aiLockChannels;
        public string aiLockBars = "";
        /// <summary>セクション下書きを最後まで自動で進める（false なら 1 段ずつ聴いて「次へ」）。</summary>
        public bool aiDraftAuto = true;

        public Pattern CurrentPattern => song != null ? song.GetPattern(patternIndex) : null;

        /// <summary>セル単位（列なし）で編集するビューか。</summary>
        public bool CellMode => view != PatternViewKind.Tracker;

        /// <summary>カーソル位置のセル（ポリメーターの折り返しを考慮）。</summary>
        public Cell CursorCell
        {
            get
            {
                var p = CurrentPattern;
                return p != null ? p.tracks[cursorCh].cells[p.CellIndex(cursorCh, cursorRow)] : Cell.Blank;
            }
        }

        /// <summary>インデックス・カーソルを曲の範囲内に収める。</summary>
        public void Clamp()
        {
            if (song == null) return;
            orderIndex = Mathf.Clamp(orderIndex, 0, song.order.Count - 1);
            patternIndex = Mathf.Clamp(patternIndex, 0, song.patterns.Count - 1);
            cursorRow = Mathf.Clamp(cursorRow, 0, CurrentPattern.length - 1);
            startRow = Mathf.Clamp(startRow, 0, Pattern.MaxRows - 1);
            cursorCh = Mathf.Clamp(cursorCh, 0, Channels - 1);
            if (HasSelection)
            {
                selRow = Mathf.Clamp(selRow, 0, CurrentPattern.length - 1);
                selCh = Mathf.Clamp(selCh, 0, Channels - 1);
            }
            cursorCol = Mathf.Clamp(cursorCol, 0, TrackerColumns - 1);
            octave = Mathf.Clamp(octave, 0, MaxOctave);
            editStep = Mathf.Clamp(editStep, 0, MaxEditStep);
            if (view != PatternViewKind.Tracker && view != PatternViewKind.PianoRoll) view = PatternViewKind.Tracker;
            if (lowerTab < LowerTab.Mixer || lowerTab > LowerTab.Master) lowerTab = LowerTab.Mixer;
            if (rightTab < RightTab.Inspector || rightTab > RightTab.Tools) rightTab = RightTab.Inspector;
            aiAction = Mathf.Clamp(aiAction, 0, AiAction.All.Length - 1);
        }
    }
}
