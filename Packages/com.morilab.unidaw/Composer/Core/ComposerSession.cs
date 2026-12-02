using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>
    /// コンポーザーの編集セッション：曲・カーソル・パターン/順序表の選択と、Undo 付きの編集操作。
    /// UI には依存せず、変化は <see cref="Changed"/>、利用者への通知は <see cref="Notified"/> で伝える。
    /// </summary>
    public sealed class ComposerSession
    {
        public delegate void CellEdit(ref Cell c);

        public ComposerState State { get; }
        public Transport Transport { get; }

        /// <summary>表示を更新すべき変化があった。</summary>
        public event Action Changed;
        /// <summary>利用者に知らせたいメッセージ（読み取り専用の警告など）。</summary>
        public event Action<string> Notified;

        /// <summary>曲の中身が書き換えられた（編集・Undo/Redo・ミキサーのライブ操作）。保存はこれを見る。</summary>
        public event Action<Song> SongModified;

        /// <summary>このセッションのホスト（Undo・読み取り専用の判定・時計・メニュー）。</summary>
        public IDawPlatform Platform { get; }

        /// <summary>チャンネルごとの入力楽器（セッションごと。MIDI 入力を持っている間はブリッジと共有）。</summary>
        readonly int[] channelInstrument = UniDAWMidiBridge.DefaultInstruments();

        /// <param name="platform">null なら作った時点の <see cref="DawPlatform.Current"/>。</param>
        public ComposerSession(ComposerState state, Transport transport, IDawPlatform platform = null)
        {
            State = state;
            Transport = transport;
            Platform = platform ?? transport?.Platform ?? DawPlatform.Current;
        }

        /// <summary>曲を変更済みにする（ホストの Dirty と <see cref="SongModified"/>）。</summary>
        public void MarkModified()
        {
            if (Song == null) return;
            Platform.MarkDirty(Song);
            SongModified?.Invoke(Song);
        }

        // ---- MIDI 入力（デバイスは 1 つなので、最後に触ったセッションが受け取る）

        /// <summary>MIDI 入力の受け取り先をこのセッションにする。</summary>
        public void ClaimMidiInput()
        {
            UniDAWMidiBridge.Owner = this;
            SyncMidiInput();
        }

        /// <summary>MIDI 入力を持っていれば手放す（画面を閉じるとき）。</summary>
        public void ReleaseMidiInput()
        {
            if (UniDAWMidiBridge.Owner == this) UniDAWMidiBridge.Owner = null;
        }

        /// <summary>MIDI 入力を持っているか（持ち主がいなければ受け取る）。</summary>
        public bool OwnsMidiInput
        {
            get
            {
                if (UniDAWMidiBridge.Owner == null) UniDAWMidiBridge.Owner = this;
                return UniDAWMidiBridge.Owner == this;
            }
        }

        /// <summary>毎フレーム：MIDI 入力を持っていれば、発音先・チャンネル・楽器をブリッジへ渡す。</summary>
        public void SyncMidiInput()
        {
            if (!OwnsMidiInput) return;
            UniDAWMidiBridge.Engine = Transport?.Engine;
            UniDAWMidiBridge.TargetChannel = State.cursorCh;
            UniDAWMidiBridge.Instruments = channelInstrument;
        }

        public Song Song => State.song;
        public Pattern CurrentPattern => State.CurrentPattern;
        public int CursorRow => State.cursorRow;
        public int CursorChannel => State.cursorCh;
        public int CursorCol => State.cursorCol;
        public bool IsReadOnly => Platform.IsReadOnly(State.song) || State.song != null && State.song.IsNewerFormat;

        public void NotifyChanged() => Changed?.Invoke();
        public void Notify(string message) => Notified?.Invoke(message);

        // ---- 曲・選択 --------------------------------------------------------------

        public void SetSong(Song s)
        {
            State.song = s;
            if (s != null) s.Validate();
            State.Clamp();
            Transport.Attach(s);
            ClearInstrumentGate();
            if (s != null) for (int c = 0; c < s.Channels; c++) FollowInstrument(c);
            Changed?.Invoke();
            if (s != null && s.IsNewerFormat)
                Notify(Loc.T($"新しい版の UniDAW で保存された曲です（データ版 {s.formatVersion}）。壊さないよう読み取り専用で開きます。UniDAW を更新してください", $"This song was saved by a newer UniDAW (data version {s.formatVersion}). It opens read-only to keep it safe. Please update UniDAW"));
        }

        /// <summary>Undo/Redo 後：データの整合を取り直して再表示。</summary>
        public void OnUndoRedo()
        {
            if (Song == null) return;
            Song.Validate();
            State.Clamp();
            State.ReanchorStart();
            // Undo で楽器が消えたら、チャンネルの選択楽器を範囲内に戻す
            for (int c = 0; c < Song.Channels; c++)
                channelInstrument[c] = Mathf.Clamp(channelInstrument[c], 0, Mathf.Max(0, Song.instruments.Count - 1));
            SongModified?.Invoke(Song);
            Changed?.Invoke();
        }

        /// <summary>カーソルを動かす。extend なら範囲選択を広げ（起点は動かす前のカーソル）、そうでなければ選択を外す。</summary>
        public void SetCursor(int row, int ch, int col, bool extend = false)
        {
            if (Song == null) return;
            if (!extend) State.selRow = State.selCh = -1;
            else if (!State.HasSelection) { State.selRow = State.cursorRow; State.selCh = State.cursorCh; }
            State.cursorRow = row;
            State.cursorCh = ch;
            State.cursorCol = col;
            State.Clamp();
            FollowInstrument(State.cursorCh);
            ClaimMidiInput();
            Changed?.Invoke();
        }

        /// <summary>ノート入力後などにカーソルを編集ステップ分進める。</summary>
        public void Advance()
        {
            var p = CurrentPattern;
            if (p == null || State.editStep <= 0) return;
            State.cursorRow = (State.cursorRow + State.editStep) % p.length;
            Changed?.Invoke();
        }

        public void SelectPattern(int idx)
        {
            if (Song == null) return;
            State.patternIndex = Mathf.Clamp(idx, 0, Song.patterns.Count - 1);
            State.Clamp();
            Changed?.Invoke();
        }

        /// <summary>
        /// パターン一覧のダブルクリック：曲中でそのパターンが出る位置（選択中のエントリ、無ければ最初の位置）の頭を編集画面に開く。
        /// 鳴らさない。曲に並べていなければパターンを選ぶだけ。チャンネルは今のまま。
        /// </summary>
        public void OpenPattern(int idx)
        {
            if (Song == null || idx < 0 || idx >= Song.patterns.Count) return;
            int order = State.orderIndex >= 0 && State.orderIndex < Song.order.Count && Song.order[State.orderIndex] == idx
                ? State.orderIndex : Song.order.IndexOf(idx);
            if (order >= 0)
            {
                FocusAt(order, 0, State.cursorCh);
                return;
            }
            State.revealSerial++;
            SelectPattern(idx);
            SetCursor(0, State.cursorCh, 0);
        }

        public void SelectOrder(int idx)
        {
            if (Song == null) return;
            State.orderIndex = Mathf.Clamp(idx, 0, Song.order.Count - 1);
            State.patternIndex = Song.order[State.orderIndex];
            // 別のエントリを選んだら開始位置もその頭へ（再生追従では動かさない）
            if (!State.StartInSong || State.startOrder != State.orderIndex)
                State.SetStart(State.orderIndex, State.patternIndex, 0);
            State.Clamp();
            Changed?.Invoke();
        }

        /// <summary>頭出し（順序表の先頭・行 0）。再生中なら先頭から鳴らし直す。</summary>
        public void GoToStart()
        {
            if (Song == null) return;
            State.orderIndex = 0;
            State.patternIndex = Song.order[0];
            State.cursorRow = 0;
            State.SetStart(0, State.patternIndex, 0);
            State.Clamp();
            if (Transport.IsPlaying) Transport.Start();
            Changed?.Invoke();
        }

        /// <summary>再生開始位置を置く（ルーラー・行番号のクリック）。再生中ならそこから鳴らし直す。</summary>
        public void SetStartRow(int row)
        {
            var p = State.CurrentPattern;
            if (p == null) return;
            row = Mathf.Clamp(row, 0, p.length - 1);
            int order = State.ViewOrder;
            if (row == State.ShownStartRow && order == State.startOrder) return;
            State.SetStart(order, State.patternIndex, row);
            if (Transport.IsPlaying) Transport.Start();
            Changed?.Invoke();
        }

        /// <summary>順序表のエントリ <paramref name="order"/> の <paramref name="row"/> 行目を再生開始位置にして、そのエントリを選ぶ（アレンジ帯のルーラー）。再生中ならそこから鳴らし直す。</summary>
        public void SetStartAt(int order, int row)
        {
            if (Song == null || Song.order.Count == 0) return;
            order = Mathf.Clamp(order, 0, Song.order.Count - 1);
            var p = Song.GetPattern(Song.order[order]);
            if (p == null) return;
            State.orderIndex = order;
            State.patternIndex = Song.order[order];
            State.SetStart(order, State.patternIndex, Mathf.Clamp(row, 0, p.length - 1));
            State.Clamp();
            if (Transport.IsPlaying) Transport.Start();
            Changed?.Invoke();
        }

        /// <summary>
        /// アレンジ帯のダブルクリック：そのエントリを編集画面に開き、カーソルをチャンネル・行に置いて再生開始位置もそこへ。
        /// 鳴らさない（再生は Space）。表示はカーソルまでスクロールする。
        /// </summary>
        public void FocusAt(int order, int row, int ch)
        {
            if (Song == null || Song.order.Count == 0) return;
            State.revealSerial++;
            SetStartAt(order, row);
            SetCursor(State.startRow, ch, 0);
        }

        /// <summary>カーソル行を再生開始位置にして鳴らす（Shift+Space）。</summary>
        public void PlayFromCursor()
        {
            if (State.CurrentPattern == null) return;
            State.SetStart(State.ViewOrder, State.patternIndex, Mathf.Clamp(State.cursorRow, 0, State.CurrentPattern.length - 1));
            Transport.Start();
            Changed?.Invoke();
        }

        /// <summary>順序表の前後へ移動（テンキー − / ＋）。再生中ならそこから鳴らし直す。</summary>
        public void StepOrder(int delta)
        {
            if (Song == null) return;
            SelectOrder(State.orderIndex + delta);
            if (Transport.IsPlaying) Transport.Start();
        }

        /// <summary>再生追従：再生中の位置へ表示を移す。</summary>
        public void FollowPlayback(int pattern, int order)
        {
            if (Song == null) return;
            State.patternIndex = pattern;
            State.orderIndex = Mathf.Clamp(order, 0, Song.order.Count - 1);
            State.Clamp();
            Changed?.Invoke();
        }

        // ---- 表示・入力設定 --------------------------------------------------------

        public void SetOctave(int o)
        {
            State.octave = Mathf.Clamp(o, 0, ComposerState.MaxOctave);
            Changed?.Invoke();
        }

        public void SetEditStep(int s)
        {
            State.editStep = Mathf.Clamp(s, 0, ComposerState.MaxEditStep);
            Changed?.Invoke();
        }

        public void SetFollow(bool on) => State.follow = on;

        public void SetRecording(bool on)
        {
            State.recording = on;
            Changed?.Invoke();
        }

        public void SetView(PatternViewKind kind)
        {
            if (State.view == kind) return;
            State.view = kind;
            Changed?.Invoke();
        }

        public void SetRollTool(RollTool tool)
        {
            if (State.rollTool == tool) return;
            State.rollTool = tool;
            Changed?.Invoke();
        }

        /// <summary>画面の言語が変わった（ホストが画面を作り直す）。</summary>
        public event Action LanguageChanged;

        /// <summary>画面の言語を変えて保存する。文言は作るときに決まるので、ホストが <see cref="LanguageChanged"/> で作り直す。</summary>
        /// <summary>画面を作り直してもらう（音源構成を変えてチャンネルの数・名前が変わったとき）。</summary>
        public void RequestRebuild() => LanguageChanged?.Invoke();

        public void SetLanguage(UiLanguage language)
        {
            if (Loc.Language == language) return;
            UiLanguagePref.Save(Platform, language);
            LanguageChanged?.Invoke();
        }

        public void SetKeyPreset(DawKeyPreset preset)
        {
            DawKeys.Preset = preset;
            Changed?.Invoke();
        }

        /// <summary>下ゾーンの開閉（Cubase: Ctrl+Alt+E）。</summary>
        public void ToggleLowerZone()
        {
            State.lowerOpen = !State.lowerOpen;
            Changed?.Invoke();
        }

        /// <summary>上部のアレンジ帯の開閉（Ctrl+Alt+A）。</summary>
        public void ToggleBandZone()
        {
            State.bandOpen = !State.bandOpen;
            Changed?.Invoke();
        }

        /// <summary>左ゾーン（パターン一覧）の開閉（Cubase: Ctrl+Alt+L）。</summary>
        public void ToggleLeftZone()
        {
            State.leftOpen = !State.leftOpen;
            Changed?.Invoke();
        }

        /// <summary>右ゾーン（インスペクター）の開閉（Cubase: Ctrl+Alt+R）。</summary>
        public void ToggleRightZone()
        {
            State.rightOpen = !State.rightOpen;
            Changed?.Invoke();
        }

        public void ShowRightZone()
        {
            if (State.rightOpen) return;
            State.rightOpen = true;
            Changed?.Invoke();
        }

        /// <summary>キー操作の一覧（F1）の表示・非表示。</summary>
        public void SetKeyHelp(bool open)
        {
            if (State.keyHelpOpen == open) return;
            State.keyHelpOpen = open;
            Changed?.Invoke();
        }

        /// <summary>右ゾーンを開いてタブを切り替える。</summary>
        public void ShowRightTab(RightTab tab)
        {
            State.rightOpen = true;
            State.rightTab = tab;
            Changed?.Invoke();
        }

        /// <summary>
        /// 境界ドラッグで決まった大きさを覚える。ドラッグ中の見た目は UI が直接変えるので、
        /// 全体の再描画（Changed）は起こさない。
        /// </summary>
        public void SetPanelSize(PanelEdge edge, float size)
        {
            switch (edge)
            {
                case PanelEdge.Left: State.leftWidth = Mathf.Clamp(size, ComposerState.MinSideWidth, ComposerState.MaxSideWidth); break;
                case PanelEdge.Right: State.rightWidth = Mathf.Clamp(size, ComposerState.MinSideWidth, ComposerState.MaxSideWidth); break;
                case PanelEdge.Lower: State.lowerHeight = Mathf.Clamp(size, ComposerState.MinLowerHeight, ComposerState.MaxLowerHeight); break;
                case PanelEdge.Band: State.bandHeight = Mathf.Clamp(size, ComposerState.MinBandHeight, ComposerState.MaxBandHeight); break;
            }
        }

        /// <summary>下ゾーンのタブを表示。すでにそのタブが開いていれば閉じる（F3 のミキサー切替と同じ挙動）。</summary>
        public void ToggleLowerTab(LowerTab tab)
        {
            if (State.lowerOpen && State.lowerTab == tab) State.lowerOpen = false;
            else ShowLowerTab(tab);
            Changed?.Invoke();
        }

        public void ShowLowerTab(LowerTab tab)
        {
            State.lowerOpen = true;
            State.lowerTab = tab;
            Changed?.Invoke();
        }

        public void SetArrangeZoom(float zoom)
        {
            State.arrangeZoom = Mathf.Clamp(zoom, ComposerState.MinArrangeZoom, ComposerState.MaxArrangeZoom);
            Changed?.Invoke();
        }

        public void SetMacro(MacroKind kind)
        {
            if (State.macro == kind) return;
            State.macro = kind;
            Changed?.Invoke();
        }

        // ---- 編集の土台 ------------------------------------------------------------

        public bool CanEdit()
        {
            if (Song == null) return false;
            if (IsReadOnly)
            {
                Notify(Loc.T("読み取り専用の Song です（編集用に複製してください）", "This Song is read-only (make an editable copy)"));
                return false;
            }
            return true;
        }

        /// <summary>Undo 記録 → 変更 → Dirty → 状態補正 → 通知、の共通手順。</summary>
        bool Edit(string undoName, Action change)
        {
            if (!CanEdit()) return false;
            Platform.RecordUndo(Song, undoName);
            var heads = InstrumentPlace.SnapshotHeads(Song);
            change();
            // パターン先頭の楽器を補う（ノートは場所の楽器で鳴るので、先頭より前の音に楽器が要る）
            if (Song != null) InstrumentPlace.FillHeads(Song, heads, ch => ch < channelInstrument.Length ? channelInstrument[ch] : -1);
            MarkModified();
            State.Clamp();
            Changed?.Invoke();
            return true;
        }

        public void ModifySong(string undoName, Action<Song> change) => Edit(undoName, () => change(Song));

        public void ModifyPattern(string undoName, Action<Pattern> change) => Edit(undoName, () => change(CurrentPattern));

        public void ModifyCell(string undoName, CellEdit change) =>
            ModifyCellAt(State.patternIndex, State.cursorCh, State.cursorRow, undoName, change);

        /// <summary>任意位置のセルを編集。ポリメーターでは表示・再生と同じ（折り返した）セルへ書く。</summary>
        public void ModifyCellAt(int pat, int ch, int row, string undoName, CellEdit change, int loop = 0)
        {
            var p = Song != null ? Song.GetPattern(pat) : null;
            if (p == null || row < 0 || row >= p.length) return;
            Edit(undoName, () => change(ref p.tracks[ch].cells[p.CellIndex(ch, row, loop)]));
        }

        // ---- 曲の設定 --------------------------------------------------------------

        public void SetTitle(string title) => ModifySong("Song Title", s => s.title = string.IsNullOrWhiteSpace(title) ? s.title : title.Trim());
        public void SetArtist(string artist) => ModifySong("Song Artist", s => s.artist = (artist ?? "").Trim());
        public void SetBpm(float bpm) => ModifySong("BPM", s => s.bpm = Mathf.Clamp(bpm, 20, 400));
        public void SetRowsPerBeat(int rpb) => ModifySong("Rows/Beat", s => s.rowsPerBeat = Mathf.Clamp(rpb, 1, 16));
        public void SetSpeed(int speed) => ModifySong("Speed", s => s.speed = Mathf.Clamp(speed, 1, 31));
        public void SetHardwareAccurate(bool on) => ModifySong("FC Hardware Mode", s => s.hardwareAccurate = on);

        /// <summary>チャンネルの役割を決める（Auto で種類から自動）。</summary>
        public void SetRole(int ch, TrackRole role)
        {
            if (Song == null || ch < 0 || ch >= Song.Channels || Song.roles == null || ch >= Song.roles.Count || Song.roles[ch] == role) return;
            ModifySong("Track Role", s => s.roles[ch] = role);
        }

        /// <summary>音源構成（本体・DPCM・拡張音源）を変える。チャンネルの並びが変わると画面は ComposerRoot が作り直す（Undo でも）。</summary>
        public void SetChips(ChipBase chip, bool dpcm, ChipExpansion expansion, int n163Channels)
        {
            if (Song == null) return;
            ModifySong("Sound Chips", x => x.SetChips(chip, dpcm, expansion, n163Channels));
            State.cursorCh = Math.Min(State.cursorCh, Song.Channels - 1);
        }

        public void SetDpcm(bool on) { if (Song != null) SetChips(Song.chip, on, Song.expansion, Song.n163Channels); }

        public void SetChip(ChipBase chip) { if (Song != null) SetChips(chip, Song.dpcm, Song.expansion, Song.n163Channels); }

        public void SetExpansion(ChipExpansion expansion, int n163Channels) { if (Song != null) SetChips(Song.chip, Song.dpcm, expansion, n163Channels); }

        /// <summary>編集中の楽器の波形メモリを差し替える（GB の Wave・N163 用。長さ違いは 32 段に揃える）。</summary>
        public void SetWave(int[] values) => ModifyInstrument("Edit Wave", i => i.wave = Instrument.FitWave(values));

        /// <summary>編集中の楽器が鳴らす波形の種類を決める。</summary>
        public void SetVoice(InstrumentVoice v) => ModifyInstrument("Instrument Voice", i => i.voice = v);

        /// <summary>編集中の楽器の表示の色（0 で自動）。</summary>
        public void SetInstrumentColor(int color) => ModifyInstrument("Instrument Color", i => i.color = color);

        /// <summary>DPCM サンプルを末尾に足す（上限 <see cref="DpcmSample.MaxSamples"/>）。</summary>
        public void AddSample(DpcmSample smp)
        {
            if (Song == null || smp == null) return;
            if (Song.samples.Count >= DpcmSample.MaxSamples)
            {
                Notify(Loc.T($"サンプルは {DpcmSample.MaxSamples} 個までです", $"Up to {DpcmSample.MaxSamples} samples"));
                return;
            }
            ModifySong("Add Sample", x => x.samples.Add(smp));
            Notify(Loc.T($"S{Song.samples.Count - 1:X2} {smp.name} を足しました（{smp.Seconds:0.00} 秒・{smp.data.Length} バイト）",
                $"Added S{Song.samples.Count - 1:X2} {smp.name} ({smp.Seconds:0.00} s, {smp.data.Length} bytes)"));
        }

        /// <summary>サンプルを消す（後ろのサンプルを使うノートは番号を 1 つ詰める）。</summary>
        public void RemoveSample(int index)
        {
            if (Song?.GetSample(index) == null) return;
            ModifySong("Remove Sample", x =>
            {
                x.samples.RemoveAt(index);
                for (int ch = 0; ch < x.Channels; ch++)
                {
                    if (x.Kind(ch) != ChannelKind.Dpcm) continue;
                    foreach (var p in x.patterns)
                    {
                        var cells = p.tracks[ch].cells;
                        for (int r = 0; r < cells.Length; r++)
                            if (cells[r].HasNote && cells[r].note > index) cells[r].note--;
                    }
                }
            });
        }

        public void SetSampleRate(int index, int rate) => EditSample(index, "Sample Rate", x => x.rate = Math.Max(0, Math.Min(15, rate)));
        public void SetSampleLoop(int index, bool loop) => EditSample(index, "Sample Loop", x => x.loop = loop);
        public void RenameSample(int index, string name) => EditSample(index, "Rename Sample", x => x.name = string.IsNullOrWhiteSpace(name) ? x.name : name.Trim());

        void EditSample(int index, string undoName, Action<DpcmSample> change)
        {
            if (Song?.GetSample(index) == null) return;
            ModifySong(undoName, x => change(x.samples[index]));
        }

        // ---- パターン --------------------------------------------------------------

        public void RenamePattern(string name) => ModifyPattern("Rename Pattern", p => p.name = name);
        public void ResizePattern(int length) => ModifyPattern("Pattern Length", p => p.Resize(length));

        /// <summary>パターン index の名前を変える。</summary>
        public void RenamePattern(int index, string name)
        {
            var p = Song?.GetPattern(index);
            if (p != null && !string.IsNullOrWhiteSpace(name)) ModifySong("Rename Pattern", _ => p.name = name.Trim());
        }

        /// <summary>パターン index の行数を変える。</summary>
        public void ResizePattern(int index, int length)
        {
            var p = Song?.GetPattern(index);
            if (p != null && p.length != length) ModifySong("Pattern Length", _ => p.Resize(length));
        }

        /// <summary>パターン番号が変わった回数（削除・並べ替え。覚えたパターン番号を使う処理はこれで古さを知る）。</summary>
        public int PatternRemovals { get; private set; }

        /// <summary>曲中で使われている回数（パターンごと）。</summary>
        public static int[] PatternUses(Song song)
        {
            var uses = new int[song.patterns.Count];
            foreach (int pi in song.order)
                if (pi >= 0 && pi < uses.Length) uses[pi]++;
            return uses;
        }

        /// <summary>
        /// パターン index を消す（1 回の Undo）。曲中のそのエントリも外し、後ろのパターン番号を詰める。最後の 1 つは消せない。
        /// </summary>
        public bool DeletePattern(int index)
        {
            if (Song == null || index < 0 || index >= Song.patterns.Count || Song.patterns.Count <= 1) return false;
            return Edit("Delete Pattern", () => RemovePatterns(new[] { index }));
        }

        /// <summary>曲中で使っていないパターンをまとめて消す（1 回の Undo）。消した数を返す（全部が未使用なら 1 つ残す）。</summary>
        public int DeleteUnusedPatterns()
        {
            if (Song == null) return 0;
            var uses = PatternUses(Song);
            var unused = Enumerable.Range(0, uses.Length).Where(i => uses[i] == 0).ToList();
            if (unused.Count == uses.Length) unused.RemoveAt(0);
            if (unused.Count == 0 || !Edit("Delete Unused Patterns", () => RemovePatterns(unused))) return 0;
            return unused.Count;
        }

        /// <summary>
        /// パターンの並べ替え：from 番を to 番へ移す（1 回の Undo）。曲中のエントリ・編集中・再生開始の印の番号も付け替える。
        /// </summary>
        public bool MovePattern(int from, int to)
        {
            if (Song == null || from < 0 || from >= Song.patterns.Count || to < 0 || to >= Song.patterns.Count || from == to) return false;
            return Edit("Move Pattern", () =>
            {
                var song = Song;
                int Map(int i) => i == from ? to
                    : from < to ? (i > from && i <= to ? i - 1 : i)
                    : (i >= to && i < from ? i + 1 : i);
                var p = song.patterns[from];
                song.patterns.RemoveAt(from);
                song.patterns.Insert(to, p);
                for (int o = 0; o < song.order.Count; o++) song.order[o] = Map(song.order[o]);
                State.patternIndex = Map(State.patternIndex);
                State.startPattern = Map(State.startPattern);
                PatternRemovals++;
            });
        }

        void RemovePatterns(IEnumerable<int> indices)
        {
            var song = Song;
            foreach (int index in indices.Distinct().OrderByDescending(i => i))
            {
                for (int o = song.order.Count - 1; o >= 0; o--)
                    if (song.order[o] == index)
                    {
                        song.RemoveOrder(o);
                        State.OnOrderRemoved(o);
                    }
                for (int o = 0; o < song.order.Count; o++)
                    if (song.order[o] > index) song.order[o]--;
                song.patterns.RemoveAt(index);
                if (State.patternIndex > index || State.patternIndex == index && index == song.patterns.Count) State.patternIndex--;
                if (State.startPattern > index) State.startPattern--;
                else if (State.startPattern == index) State.startPattern = 0;
            }
            if (song.order.Count == 0) song.InsertOrder(0, 0);
            // 印のエントリが残っていれば、そのパターンに合わせる
            if (State.startOrder >= 0 && State.startOrder < song.order.Count) State.startPattern = song.order[State.startOrder];
            PatternRemovals++;
        }

        /// <summary>トラック長（0 またはパターン長以上 = パターン長）。パターン長より短いとポリメーター。</summary>
        public void SetTrackLength(int ch, int len)
        {
            ModifyPattern("Track Length", p =>
            {
                int l = Mathf.Clamp(len, 0, p.length);
                p.tracks[ch].length = l >= p.length ? 0 : l;
            });
        }

        public void NewPattern()
        {
            int len = CurrentPattern?.length ?? 64;
            ModifySong("New Pattern", s =>
            {
                s.patterns.Add(new Pattern(len, $"P{s.patterns.Count:X2}", s.Channels));
                State.patternIndex = s.patterns.Count - 1;
            });
        }

        public void ClonePattern()
        {
            ModifySong("Clone Pattern", s =>
            {
                var c = CurrentPattern.Clone();
                c.name += "'";
                s.patterns.Add(c);
                State.patternIndex = s.patterns.Count - 1;
            });
        }

        // ---- インストゥルメント ----------------------------------------------------

        /// <summary>チャンネルで入力に使うインストゥルメント番号（MIDI 入力と共有）。</summary>
        public int ChannelInstrument(int ch) => channelInstrument[ch];

        /// <summary>今のパターンの ch・row で鳴る楽器（場所の楽器・この音だけ。無ければチャンネルの入力用楽器）。</summary>
        public int InstrumentAt(int ch, int row)
        {
            var p = CurrentPattern;
            int k = p != null && row >= 0 && row < p.length ? InstrumentPlace.SoundingAt(p, ch, p.CellIndex(ch, row)) : -1;
            return k >= 0 ? k : ChannelInstrument(ch);
        }

        /// <summary>編集する楽器をカーソル位置で鳴る楽器に合わせる（鳴る楽器が無い・DPCM なら今のまま）。</summary>
        void FollowInstrument(int ch)
        {
            var p = CurrentPattern;
            if (p == null || ch >= p.tracks.Length || InstrumentPlace.Exempt(Song.Kind(ch))) return;
            int k = InstrumentPlace.SoundingAt(p, ch, p.CellIndex(ch, Math.Min(State.cursorRow, p.length - 1)));
            if (k >= 0 && k < Song.instruments.Count) channelInstrument[ch] = k;
        }

        public Instrument CursorInstrument => Song != null ? Song.GetInstrument(ChannelInstrument(State.cursorCh)) : null;

        /// <summary>楽器を強調する（-1 で解除）。</summary>
        public void FocusInstrument(int inst)
        {
            State.focusInstrument = Song != null && inst >= 0 && inst < Song.instruments.Count ? inst : -1;
            Changed?.Invoke();
        }

        /// <summary>楽器の帯のダブルクリック：その楽器を ch の編集する楽器にして、下ゾーンの楽器エディタを開く。強調もその楽器に。</summary>
        public void EditInstrument(int ch, int inst)
        {
            if (Song == null || inst < 0 || inst >= Song.instruments.Count || ch < 0 || ch >= channelInstrument.Length) return;
            channelInstrument[ch] = inst;
            State.focusInstrument = inst;
            ShowLowerTab(LowerTab.Instrument);
        }

        /// <summary>楽器のミュートを切り替える（再生だけ。曲には保存しない）。</summary>
        public void ToggleInstrumentMute(int inst)
        {
            if (Song == null || inst < 0 || inst >= Song.instruments.Count) return;
            State.mutedInstruments ??= new HashSet<int>();
            if (!State.mutedInstruments.Remove(inst)) State.mutedInstruments.Add(inst);
            Transport.ApplyInstrumentGate();
            Changed?.Invoke();
        }

        /// <summary>楽器のソロを切り替える（その楽器の音符だけ鳴らす。もう一度で解除）。</summary>
        public void ToggleInstrumentSolo(int inst)
        {
            if (Song == null || inst < 0 || inst >= Song.instruments.Count) return;
            State.soloInstrument = State.soloInstrument == inst ? -1 : inst;
            Transport.ApplyInstrumentGate();
            Changed?.Invoke();
        }

        void ClearInstrumentGate()
        {
            State.soloInstrument = -1;
            State.mutedInstruments?.Clear();
            State.focusInstrument = -1;
            Transport.ApplyInstrumentGate();
        }

        int loopAuditionInst = -1;

        /// <summary>楽器のループ試聴中か（その楽器だけソロでパターンをループ再生している）。</summary>
        public bool LoopAuditioning => Transport.IsPlaying && loopAuditionInst >= 0 && State.soloInstrument == loopAuditionInst;

        /// <summary>
        /// 編集中の楽器だけをソロにして、その楽器を使うパターンをループ再生する（もう一度で止めてソロを解除）。
        /// 今のパターンで使っていなければ、曲の中で使っている所へ移動してから鳴らす。再生中の楽器の編集は次の音符から聞こえる。
        /// </summary>
        public void ToggleLoopAudition()
        {
            if (Song == null) return;
            if (LoopAuditioning)
            {
                Transport.Stop();
                State.soloInstrument = -1;
                loopAuditionInst = -1;
                Transport.ApplyInstrumentGate();
                Changed?.Invoke();
                return;
            }
            int inst = ChannelInstrument(State.cursorCh);
            bool here = false;
            var p = CurrentPattern;
            for (int ch = 0; p != null && ch < p.tracks.Length && !here; ch++)
                here = InstrumentUse.InTrack(Song, p, ch).Exists(x => x.instrument == inst);
            if (!here)
            {
                var at = InstrumentUse.NextUse(Song, inst, State.orderIndex, State.cursorRow);
                if (at == null)
                {
                    Notify(Loc.T($"楽器 {inst:X2} は曲の中で鳴らしていないので、ループ試聴できません（▶ Audition で単音を鳴らせます）",
                        $"Instrument {inst:X2} is not played in the song, so there is nothing to loop (▶ Audition plays a single note)"));
                    return;
                }
                FocusAt(at.Value.order, at.Value.row, at.Value.ch);
            }
            State.soloInstrument = inst;
            loopAuditionInst = inst;
            Transport.PlayPatternFrom(0);
            Changed?.Invoke();
        }

        /// <summary>楽器 inst を鳴らす次の音符へ移動する（カーソルの後から、曲の最後まで行ったら頭へ）。その楽器を強調する。</summary>
        public void JumpToInstrument(int inst)
        {
            var at = InstrumentUse.NextUse(Song, inst, State.orderIndex, State.cursorRow);
            if (at == null)
            {
                Notify(Loc.T($"楽器 {inst:X2} は曲の中で鳴らしていません", $"Instrument {inst:X2} is not played anywhere in the song"));
                return;
            }
            State.focusInstrument = inst;
            FocusAt(at.Value.order, at.Value.row, at.Value.ch);
        }

        /// <summary>どのセルも使っていない楽器を消して番号を詰める（Undo 可）。</summary>
        public void RemoveUnusedInstruments()
        {
            int removed = 0;
            ModifySong("Remove Unused Instruments", s =>
            {
                int before = s.instruments.Count;
                var map = InstrumentUse.RemoveUnused(s);
                if (map == null) return;
                removed = before - s.instruments.Count;
                for (int c = 0; c < channelInstrument.Length; c++)
                {
                    int k = channelInstrument[c];
                    channelInstrument[c] = k >= 0 && k < map.Length && map[k] >= 0 ? map[k] : 0;
                }
                ClearInstrumentGate();
            });
            Notify(removed > 0
                ? Loc.T($"使っていない楽器を {removed} 個消しました（Undo で戻せます）", $"Removed {removed} unused instrument(s) (Undo restores them)")
                : Loc.T("使っていない楽器はありません", "There are no unused instruments"));
        }

        public void SetChannelInstrument(int ch, int inst)
        {
            if (inst >= 0) channelInstrument[ch] = inst;
            Changed?.Invoke();
        }

        public void ModifyInstrument(string undoName, Action<Instrument> change)
        {
            var inst = CursorInstrument;
            if (inst != null) Edit(undoName, () => change(inst));
        }

        /// <summary>編集中の楽器のマクロを丸ごと差し替える（グラフの 1 ストロークで Undo 1 回）。</summary>
        public void SetMacro(MacroKind kind, Sequence seq) =>
            ModifyInstrument("Edit " + kind + " Macro", i => i.SetMacro(kind, seq));

        public void AddInstrument(bool duplicate)
        {
            var src = CursorInstrument;
            ModifySong("Add Instrument", s =>
            {
                var inst = duplicate && src != null ? src.Clone() : new Instrument("New", "15 | 12", "", "2");
                if (duplicate) inst.name += " copy";
                s.instruments.Add(inst);
                channelInstrument[State.cursorCh] = s.instruments.Count - 1;
            });
        }

        /// <summary>ひな形（プリセット）の写しを曲に足して、カーソルのチャンネルの入力に使う楽器にする。</summary>
        public void AddInstrumentFrom(Instrument template)
        {
            if (Song == null || template == null) return;
            ModifySong("Add Instrument", s =>
            {
                s.instruments.Add(template.Clone());
                channelInstrument[State.cursorCh] = s.instruments.Count - 1;
            });
        }

        /// <summary>
        /// 音符から新しい楽器：今のパターンの ch のセル群（音符のあるもの）が鳴らしている楽器を複製し、
        /// その音符だけを新しい楽器にする（「この音だけ」。ノイズはノートの楽器を書き替える）。Undo 1 回。
        /// 新しい楽器を入力に使う楽器・強調にして楽器エディタを開く。
        /// </summary>
        public void NewInstrumentFromNotes(int ch, IEnumerable<int> cells)
        {
            var p = CurrentPattern;
            if (Song == null || p == null || ch < 0 || ch >= p.tracks.Length || cells == null || !CanEdit()) return;
            if (InstrumentPlace.Exempt(Song.Kind(ch)))
            {
                Notify(Loc.T("DPCM はサンプル番号で鳴らすので、楽器を作れません", "DPCM plays samples, so it has no instruments"));
                return;
            }
            var t = p.tracks[ch];
            var list = new List<int>();
            foreach (int i in cells)
                if (i >= 0 && i < t.cells.Length && t.cells[i].HasNote && !list.Contains(i)) list.Add(i);
            if (list.Count == 0)
            {
                Notify(Loc.T("音符を選んでから使ってください", "Select notes first"));
                return;
            }
            list.Sort();
            int src = InstrumentPlace.SoundingAt(p, ch, list[0]);
            if (src < 0) src = ChannelInstrument(ch);
            var from = Song.GetInstrument(src);
            int made = -1;
            ModifySong("New Instrument From Notes", s =>
            {
                var inst = from != null ? from.Clone() : new Instrument("New", "15 | 12", "", "2");
                inst.name = (from?.name ?? "New") + " 2";
                s.instruments.Add(inst);
                made = s.instruments.Count - 1;
                for (int k = list.Count - 1; k >= 0; k--) // 後ろから：変化点をずらしても前の音符に影響しない
                    InstrumentCommands.SetOnce(s, p, ch, list[k], made);
            });
            if (made < 0) return;
            Notify(Loc.T($"楽器 {src:X2} を複製して {made:X2} を作り、音符 {list.Count} 個をその楽器に", $"Copied instrument {src:X2} to {made:X2} and moved {list.Count} note(s) to it"));
            EditInstrument(ch, made);
        }

        /// <summary>カーソルのチャンネルの楽器を試聴する。鳴らすチャンネルは楽器に合わせる（<see cref="AuditionTarget"/>）。</summary>
        public void Audition()
        {
            int idx = ChannelInstrument(State.cursorCh);
            int ch = AuditionTarget.Channel(Song, idx, Song?.GetInstrument(idx), State.cursorCh);
            Transport.PreviewNote(ch, AuditionNote(ch), idx, 0.4);
        }

        /// <summary>プリセットを曲に入れずに、分類に合うチャンネル（Drum は Noise、リードは矩形波…）で試聴する。</summary>
        public void AuditionPreset(InstrumentPreset preset)
        {
            int ch = AuditionTarget.Channel(null, -1, preset.instrument, State.cursorCh, preset.category);
            Transport.PreviewInstrument(ch, AuditionNote(ch), preset.instrument, 0.6);
        }

        int AuditionNote(int ch) => Song.Kind(ch) == ChannelKind.Noise ? 9 : (State.octave + 1) * 12;

        /// <summary>入力に使う楽器の中身をプリセットで置き換える（Undo 可）。</summary>
        public void LoadPreset(Instrument preset)
        {
            if (preset == null) return;
            ModifyInstrument("Load Preset", i =>
            {
                var p = preset.Clone();
                i.name = p.name;
                foreach (MacroKind k in Enum.GetValues(typeof(MacroKind))) i.SetMacro(k, p.GetMacro(k));
                i.voice = p.voice;
                i.color = p.color;
            });
        }

        /// <summary>プリセットを新しい楽器として曲に足し、カーソルのチャンネルで使う。</summary>
        public void AddPreset(Instrument preset)
        {
            if (preset == null) return;
            ModifySong("Add Preset", s =>
            {
                s.instruments.Add(preset.Clone());
                channelInstrument[State.cursorCh] = s.instruments.Count - 1;
            });
        }

        // ---- 表示用の問い合わせ ----------------------------------------------------

        /// <summary>カーソルがエフェクト列にあるとき、その効果の説明（なければ一覧）。</summary>
        public string FxHelpAtCursor()
        {
            if (State.CellMode || CurrentPattern == null || State.cursorCol < 3) return null;
            var cell = State.CursorCell;
            return FxText.Help(State.cursorCol <= 4 ? cell.fx1.type : cell.fx2.type);
        }
    }
}
