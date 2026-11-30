using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 右ゾーン：上にカーソル位置の要約（タブに関係なく常に表示）、その下を Inspector / Assist / Tools のタブで切り替える。
    /// Inspector はセル・楽器・曲の設定、Assist は Claude への依頼と小節コメント、Tools は Claude を使わない入力の道具（スケール補正・伴奏・メロディ）。
    /// </summary>
    public sealed class RightPanel : VisualElement
    {
        static readonly string[] TabNames = { "Inspector", "Assist", "Tools" };

        readonly ComposerContext ctx;
        readonly Label summary;
        readonly SegmentedControl tabs;
        readonly ScrollView inspectorPage, assistPage, toolsPage;
        readonly CellInspector inspector;
        readonly InstrumentPanel instrumentPanel;
        readonly SongPanel songPanel;
        readonly AssistPanel assistPanel;
        readonly ToolsPanel toolsPanel;

        public RightPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            AddToClassList("cd-right");

            summary = new Label { tooltip = Loc.T("カーソル位置：チャンネル・行・音・楽器", "Cursor: channel, row, note, instrument") };
            summary.AddToClassList("cd-right-summary");
            Add(summary);

            tabs = new SegmentedControl(TabNames, i => ctx.Session.ShowRightTab((RightTab)i));
            tabs.AddToClassList("cd-right-tabs");
            tabs.tooltip = Loc.T("Inspector：セル・楽器・曲の設定 / Assist：Claude に頼む・小節コメント / Tools：スケール補正・伴奏・メロディ", "Inspector: cell, instrument and song settings / Assist: ask Claude, bar comments / Tools: scale fix, backing, melody");
            Add(tabs);

            inspectorPage = Page();
            inspectorPage.Add(inspector = new CellInspector(ctx));
            inspectorPage.Add(instrumentPanel = new InstrumentPanel(ctx));
            inspectorPage.Add(songPanel = new SongPanel(ctx));

            assistPage = Page();
            assistPage.Add(assistPanel = new AssistPanel(ctx));

            toolsPage = Page();
            toolsPage.Add(toolsPanel = new ToolsPanel(ctx));
        }

        ScrollView Page()
        {
            var sv = new ScrollView();
            sv.AddToClassList("cd-right-page");
            Add(sv);
            return sv;
        }

        public void Refresh()
        {
            var st = ctx.State;
            var tab = st.rightTab;
            tabs.SetIndex((int)tab);
            inspectorPage.style.display = tab == RightTab.Inspector ? DisplayStyle.Flex : DisplayStyle.None;
            assistPage.style.display = tab == RightTab.Assist ? DisplayStyle.Flex : DisplayStyle.None;
            toolsPage.style.display = tab == RightTab.Tools ? DisplayStyle.Flex : DisplayStyle.None;
            if (st.song == null || st.CurrentPattern == null)
            {
                summary.text = "—";
                return;
            }
            int ch = st.cursorCh;
            var c = st.CursorCell;
            string inst = c.instrument >= 0 ? $"Inst {c.instrument:X2}" : "Inst --";
            summary.text = $"{ctx.State.ChannelName(ch)}   Row {st.cursorRow:X2}   {NoteText.Format(c.note, ctx.State.Kind(ch))}   {inst}";
            switch (tab)
            {
                case RightTab.Inspector:
                    inspector.Refresh();
                    instrumentPanel.Refresh();
                    songPanel.Refresh();
                    break;
                case RightTab.Assist: assistPanel.Refresh(); break;
                default: toolsPanel.Refresh(); break;
            }
        }
    }
}
