using System;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// UI 部品（パネル・ビュー）が使う窓口一式。部品はウィンドウではなくこれに依存するので、
    /// 別のウィンドウや配置にも組み込める。
    /// </summary>
    public sealed class ComposerContext
    {
        readonly ComposerRoot root;

        /// <summary>画面の Composer 層をそのまま見せる（Commands を足しても ComposerRoot に足すだけでよい）。</summary>
        public ComposerContext(ComposerRoot root) => this.root = root;

        public ComposerSession Session => root.Session;
        public CellCommands Cells => root.Cells;
        public RollEditor Roll => root.Roll;
        public InstrumentCommands Instruments => root.Instruments;
        public ISongFiles Files => root.Files;
        public MixerCommands Mixer => root.Mixer;
        public OrderCommands Order => root.Order;
        public AssistCommands Assist => root.Assist;
        public CommentCommands Comments => root.Comments;
        public MasteringCommands Mastering => root.Mastering;
        public Transport Transport => Session.Transport;
        public ComposerState State => Session.State;
        public IDawPlatform Platform => Session.Platform;

        /// <summary>この画面のホストに出すメニュー。</summary>
        public DawMenu NewMenu() => new DawMenu(Platform);

        /// <summary>1 行入力の小窓を画面の上に出す（空では決定しない）。</summary>
        public void ShowPrompt(string title, string label, string initial, Action<string> ok) => NamePrompt.Show(root, title, label, initial, ok);

        /// <summary>names から 1 つ選ぶメニューを anchor の下に出す（current に印、選ぶと pick(番号)）。</summary>
        public void ShowChoiceMenu(VisualElement anchor, string[] names, int current, Action<int> pick)
        {
            var m = NewMenu();
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                m.AddItem(names[i], i == current, () => pick(k));
            }
            m.DropDown(anchor.worldBound);
        }

        /// <summary>チャンネルの役割を選ぶチップ（chOf() のチャンネル。表示は <see cref="ShowRole"/> で更新する）。</summary>
        public MenuChip RoleChip(Func<int> chOf)
        {
            var chip = new MenuChip(a =>
            {
                var song = State.song;
                int ch = chOf();
                if (song == null || ch < 0 || ch >= song.Channels) return;
                int cur = song.HasRole(ch) ? (int)song.roles[ch] : 0;
                ShowChoiceMenu(a, TrackRoles.MenuNames(song.AutoRole(ch)), cur, i => { Session.SetRole(ch, (TrackRole)i); FocusMain(); });
            }, Loc.T("チャンネルの役割（伴奏生成と Claude 提案が使う。自動はチャンネルの種類から決める）",
                "Channel role (used by backing generation and Claude suggestions; Auto picks it from the channel type)"));
            chip.AddToClassList("cd-rolechip");
            ShowRole(chip, chOf());
            return chip;
        }

        /// <summary>役割チップの表示を曲に合わせる（自動で決まった役割は薄く出す）。</summary>
        public void ShowRole(MenuChip chip, int ch)
        {
            var song = State.song;
            if (song == null || ch < 0 || ch >= song.Channels) return;
            chip.Text = TrackRoles.Name(song.Role(ch));
            chip.EnableInClassList("auto", !song.HasRole(ch));
        }

        /// <summary>キー入力をパターン編集エリアへ戻す。</summary>
        public void FocusMain() => root.FocusMain();

        /// <summary>ラベル付きフィールドの入力欄を詰める（ツールバー等の小さい欄用）。</summary>
        public static T Small<T>(T field, int inputWidth) where T : VisualElement
        {
            field.AddToClassList("cd-small");
            var input = field.Q(className: "unity-base-field__input");
            if (input != null) input.style.width = inputWidth;
            return field;
        }

        /// <summary>ボタンを横に並べる行。</summary>
        public static VisualElement ButtonRow(params VisualElement[] buttons)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-btnrow");
            foreach (var b in buttons) row.Add(b);
            return row;
        }

        public static Label Title(string text) => StyledLabel(text, "cd-panel-title");

        /// <summary>パネル内の説明文。</summary>
        public static Label Info(string text = "") => StyledLabel(text, "cd-assist-info");

        /// <summary>横並びの行を parent に足して返す。</summary>
        public static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-assist-row");
            parent.Add(row);
            return row;
        }

        public static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>ミキサー・マスターの区切り見出し。</summary>
        public static Label Caption(string text) => StyledLabel(text, "cd-fx-caption");

        public static Label StyledLabel(string text, string className)
        {
            var l = new Label(text);
            l.AddToClassList(className);
            return l;
        }
    }
}
