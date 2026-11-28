using UniDAW.Midi;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>Song を開いていないときに中央へ出す開始画面：New / Open / Import MIDI と、プロジェクト内の Song 一覧。</summary>
    public sealed class StartScreen : VisualElement
    {
        const int MaxListed = 12;

        readonly ComposerContext ctx;
        readonly VisualElement list;

        public StartScreen(ComposerContext ctx)
        {
            this.ctx = ctx;
            AddToClassList("cd-start");
            var card = new VisualElement();
            card.AddToClassList("cd-start-card");
            var title = new Label("UniDAW");
            title.AddToClassList("cd-start-title");
            card.Add(title);
            var sub = new Label(Loc.T("Song を作るか開いて始めてくださいませ。.mid をウィンドウへドロップしても読み込めますわ。", "Create or open a Song to begin. You can also drop a .mid file onto the window."));
            sub.AddToClassList("cd-start-sub");
            card.Add(sub);
            var f = ctx.Files;
            card.Add(ComposerContext.ButtonRow(
                new Button(f.NewSong) { text = "New Song", tooltip = Loc.T("空の Song を作る", "Create an empty Song") },
                new Button(f.OpenSong) { text = "Open…", tooltip = Loc.T("保存済みの Song を選んで開く", "Open a saved Song") },
                new Button(() => f.ImportMidi(VoiceAssignMode.Auto)) { text = "Import MIDI…", tooltip = Loc.T("MIDI ファイルを 4ch に割り振って Song にする", "Turn a MIDI file into a Song, spread over the 4 channels") },
                new Button(f.OpenSamples) { text = "Demo Songs…", tooltip = Loc.T("デモ曲を開く", "Open a demo song") }));
            var cap = new Label("Songs in project");
            cap.AddToClassList("cd-start-cap");
            card.Add(cap);
            list = new VisualElement();
            list.AddToClassList("cd-start-list");
            card.Add(list);
            Add(card);
        }

        public void Refresh()
        {
            list.Clear();
            var songs = ctx.Files.ListSongs();
            if (songs.Count == 0)
            {
                var none = new Label(Loc.T("（まだ Song がありません）", "(no Songs yet)"));
                none.AddToClassList("cd-start-sub");
                list.Add(none);
                return;
            }
            for (int i = 0; i < songs.Count && i < MaxListed; i++)
            {
                var e = songs[i];
                var b = new Button(() => ctx.Files.Open(e.id))
                {
                    text = e.name + "   " + e.folder,
                    tooltip = e.id,
                };
                b.AddToClassList("cd-start-song");
                list.Add(b);
            }
            if (songs.Count > MaxListed)
            {
                var more = new Label(Loc.T($"ほか {songs.Count - MaxListed} 曲は Open… から", $"{songs.Count - MaxListed} more under Open…"));
                more.AddToClassList("cd-start-sub");
                list.Add(more);
            }
        }
    }
}
