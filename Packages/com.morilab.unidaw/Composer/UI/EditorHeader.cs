using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// エディタの見出し：表示切替・表示ごとの道具・入力設定（OCT / STEP / FOLLOW）・編集中のパターン（◀▶・名前・長さ・New / Clone）。
    /// 「いま編集しているもの」に関する操作はここにまとめ、曲全体の操作は上部バーと右パネルに置く。
    /// </summary>
    public sealed class EditorHeader : VisualElement
    {
        static readonly string[] ViewNames = { "Tracker", "Piano" };
        static readonly PatternViewKind[] ViewKinds = { PatternViewKind.Tracker, PatternViewKind.PianoRoll };

        readonly ComposerContext ctx;
        readonly SegmentedControl viewSeg;
        readonly VisualElement toolsHost;
        readonly NumberBox octaveBox, stepBox;
        readonly IconButton followChip;
        readonly Label label;
        readonly TextField nameField;
        readonly IntegerField lenField;

        public EditorHeader(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;
            AddToClassList("cd-edhead");

            viewSeg = new SegmentedControl(ViewNames, i => { s.SetView(ViewKinds[i]); ctx.FocusMain(); });
            Add(Group(viewSeg));

            toolsHost = Group();
            Add(toolsHost);

            octaveBox = new NumberBox("OCT", 0, ComposerState.MaxOctave, 1, "0", v => s.SetOctave((int)v), Loc.T("ノート入力のオクターブ（[ ]）", "Octave for note input ([ ])"));
            stepBox = new NumberBox("STEP", 0, ComposerState.MaxEditStep, 1, "0", v => s.SetEditStep((int)v), Loc.T("ノート入力後に進む行数", "Rows to advance after note input"));
            followChip = IconButton.Mini(Glyph.Follow, () => s.SetFollow(!ctx.State.follow), Loc.T("再生追従：再生中は表示が再生位置に付いていく（トラッカーは縦、ピアノロールは横にめくり、別のパターンに移ればその表示へ）",
                "Follow playback: while playing, the view follows the play position (the tracker scrolls down, the piano roll pages across, and the view switches when playback moves to another pattern)"), "FOLLOW");
            followChip.AddToClassList("cd-follow");
            Add(Group(octaveBox, stepBox, followChip));

            var spacer = new VisualElement();
            spacer.AddToClassList("cd-tb-spacer");
            Add(spacer);

            var pat = Group();
            var prev = new Button(() => { s.SelectPattern(ctx.State.patternIndex - 1); ctx.FocusMain(); }) { text = "◀", tooltip = Loc.T("前のパターン", "Previous pattern") };
            prev.AddToClassList("cd-patnav");
            pat.Add(prev);
            label = new Label();
            label.AddToClassList("cd-patlabel");
            pat.Add(label);
            var next = new Button(() => { s.SelectPattern(ctx.State.patternIndex + 1); ctx.FocusMain(); }) { text = "▶", tooltip = Loc.T("次のパターン", "Next pattern") };
            next.AddToClassList("cd-patnav");
            pat.Add(next);
            nameField = new TextField { isDelayed = true, tooltip = Loc.T("パターン名", "Pattern name") };
            nameField.AddToClassList("cd-patname");
            nameField.RegisterValueChangedCallback(e => s.RenamePattern(e.newValue));
            pat.Add(nameField);
            lenField = new IntegerField("LEN") { isDelayed = true, tooltip = Loc.T("パターンの行数", "Rows in the pattern") };
            lenField.AddToClassList("cd-small");
            lenField.RegisterValueChangedCallback(e => s.ResizePattern(e.newValue));
            pat.Add(lenField);
            pat.Add(IconButton.Mini(Glyph.Plus, () => { s.NewPattern(); ctx.FocusMain(); }, Loc.T("新しいパターン：空のパターンを追加", "New pattern: add an empty pattern")));
            pat.Add(IconButton.Mini(Glyph.Duplicate, () => { s.ClonePattern(); ctx.FocusMain(); }, Loc.T("パターンを複製：現在のパターンを複製", "Clone pattern: duplicate the current pattern")));
            Add(pat);
        }

        static VisualElement Group(params VisualElement[] children)
        {
            var g = new VisualElement();
            g.AddToClassList("cd-edhead-group");
            foreach (var c in children) g.Add(c);
            return g;
        }

        public void Refresh(IPatternView view)
        {
            var st = ctx.State;
            viewSeg.SetIndex(System.Array.IndexOf(ViewKinds, st.view));
            var tools = view?.HeaderTools;
            if (tools == null) toolsHost.Clear();
            else if (tools.parent != toolsHost)
            {
                toolsHost.Clear();
                toolsHost.Add(tools);
            }
            toolsHost.style.display = tools == null ? DisplayStyle.None : DisplayStyle.Flex;
            octaveBox.SetValueWithoutNotify(st.octave);
            stepBox.SetValueWithoutNotify(st.editStep);
            followChip.Active = st.follow;

            var song = st.song;
            var p = st.CurrentPattern;
            if (song == null || p == null)
            {
                label.text = Loc.T("(Song なし)", "(no Song)");
                return;
            }
            label.text = $"{st.patternIndex:X2}/{song.patterns.Count - 1:X2}";
            nameField.SyncValue(p.name);
            lenField.SetValueWithoutNotify(p.length);
        }
    }
}
