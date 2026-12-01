using System;
using System.Text;
using UnityEngine.Networking;

namespace UniDAW.Composer
{
    /// <summary>Claude への接続方法。</summary>
    public enum ClaudeBackend { Auto = 0, ClaudeCode = 1, Api = 2 }

    /// <summary>
    /// Claude への送信。API キーで Messages API を直接呼ぶか、ローカルの Claude Code（<see cref="ClaudeCodeClient"/>）に頼む。
    /// 自動なら API キーがあれば API、なければ Claude Code。
    /// キーはこの PC の設定（エディタでは EditorPrefs）か環境変数 ANTHROPIC_API_KEY から読む（プロジェクトには書かない・ログに出さない）。
    /// </summary>
    public static class ClaudeClient
    {
        public const string Endpoint = "https://api.anthropic.com/v1/messages";
        public const string EnvVar = "ANTHROPIC_API_KEY";
        const string PrefKey = "UniDAW.Claude.ApiKey";
        const string BackendPref = "UniDAW.Claude.Backend";
        public static string[] BackendNames => Loc.English ? BackendNamesEn : BackendNamesJa;
        static readonly string[] BackendNamesJa = { "自動", "Claude Code", "API キー" };
        static readonly string[] BackendNamesEn = { "Auto", "Claude Code", "API key" };

        public static ClaudeBackend Backend
        {
            get => (ClaudeBackend)Math.Max(0, Math.Min(2, DawPlatform.Current.GetInt(BackendPref, 0)));
            set => DawPlatform.Current.SetInt(BackendPref, (int)value);
        }

        /// <summary>実際に使う接続（自動を解決したもの）。</summary>
        public static ClaudeBackend Resolve(ClaudeBackend chosen, bool hasKey, bool hasCli) =>
            chosen != ClaudeBackend.Auto ? chosen : hasKey ? ClaudeBackend.Api : hasCli ? ClaudeBackend.ClaudeCode : ClaudeBackend.Api;

        public static ClaudeBackend Effective => Resolve(Backend, ApiKey.Length > 0, ClaudeCodeClient.Available);

        /// <summary>接続の説明（表示用）。</summary>
        public static string Describe()
        {
            if (Effective == ClaudeBackend.ClaudeCode)
                return ClaudeCodeClient.Available
                    ? Loc.T("接続: Claude Code（", "Connection: Claude Code (") + ClaudeCodeClient.ExecutablePath + Loc.T("）のログインを使います。送るのは曲の音符・コード・頼みごとだけです", ") login. Only the notes, chords and your request are sent")
                    : Loc.T("接続: Claude Code が見つかりません（claude をインストールしてログイン、または API キー）", "Connection: Claude Code not found (install claude and log in, or use an API key)");
            return KeySource != null
                ? Loc.T($"接続: API キー（{KeySource}）。送るのは曲の音符・コード・頼みごとだけです", $"Connection: API key ({KeySource}). Only the notes, chords and your request are sent")
                : Loc.T($"API キーが未設定です（「API キー…」か環境変数 {EnvVar}）。Claude Code があれば接続を切り替えられます", $"No API key (use API Key… or the {EnvVar} environment variable). With Claude Code installed you can switch the connection");
        }

        const int TimeoutSeconds = 600;
        const int MaxTokens = 32000;

        public static string StoredKey
        {
            get => DawPlatform.Current.GetString(PrefKey, "");
            set
            {
                if (string.IsNullOrWhiteSpace(value)) DawPlatform.Current.DeleteKey(PrefKey);
                else DawPlatform.Current.SetString(PrefKey, value.Trim());
            }
        }

        static string EnvKey => Environment.GetEnvironmentVariable(EnvVar) ?? "";

        public static string ApiKey => StoredKey.Length > 0 ? StoredKey : EnvKey.Trim();

        /// <summary>キーの出どころ（表示用）。なければ null。</summary>
        public static string KeySource => StoredKey.Length > 0 ? Loc.T("この PC に保存", "saved on this PC") : EnvKey.Trim().Length > 0 ? Loc.T("環境変数 ", "environment variable ") + EnvVar : null;

        /// <summary>
        /// 依頼文を送る（schema の JSON で返すよう頼む）。done(返答 JSON, 通信エラー) はメインスレッドで 1 回だけ呼ばれる
        /// （API の HTTP エラーも本文を返す）。戻り値を呼ぶと中止（done は呼ばれない）。
        /// </summary>
        public static Action Send(string model, string system, string schema, string userMessage, Action<string, string> done, IDawPlatform platform = null) =>
            Send(model, new[] { system }, schema, userMessage, done, platform);

        /// <summary>システムプロンプトを固定の塊ごとに分けて送る（API では塊ごとにキャッシュの区切りを付ける。共通のものを先に）。</summary>
        public static Action Send(string model, string[] system, string schema, string userMessage, Action<string, string> done, IDawPlatform platform = null) =>
            Effective == ClaudeBackend.ClaudeCode
                ? ClaudeCodeClient.Send(model, string.Join("\n\n", system), schema, userMessage, done, platform)
                : SendApi(BuildApiBody(model, system, schema, userMessage), done, platform ?? DawPlatform.Current);

        /// <summary>Messages API へのリクエスト本文（構造化出力・effort medium・サーバー側フォールバック）。</summary>
        public static string BuildApiBody(string model, string system, string schema, string userMessage) =>
            BuildApiBody(model, new[] { system }, schema, userMessage);

        /// <summary>
        /// system の塊それぞれに 1 時間のキャッシュの区切りを付ける（頼む間隔は人の考える時間で数分空くので 5 分では切れやすい）。
        /// 依頼ごとに変わる曲の内容は messages 側なので、区切りより前は毎回同じ文面になる。
        /// </summary>
        public static string BuildApiBody(string model, string[] system, string schema, string userMessage) =>
            "{\"model\":" + JsonString(model) +
            ",\"max_tokens\":" + MaxTokens +
            ",\"system\":[" + string.Join(",", System.Linq.Enumerable.Select(system, t =>
                "{\"type\":\"text\",\"text\":" + JsonString(t) + ",\"cache_control\":{\"type\":\"ephemeral\",\"ttl\":\"1h\"}}")) + "]" +
            ",\"messages\":[{\"role\":\"user\",\"content\":" + JsonString(userMessage) + "}]" +
            ",\"output_config\":{\"effort\":\"medium\",\"format\":{\"type\":\"json_schema\",\"schema\":" + schema + "}}" +
            ",\"fallbacks\":\"default\"}";

        /// <summary>JSON 文字列リテラル。</summary>
        public static string JsonString(string s)
        {
            s ??= "";
            var sb = new StringBuilder(s.Length + 2).Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        /// <summary>返答の usage を 1 行に（キャッシュが効いているかの確認用）。無ければ null。</summary>
        public static string UsageLine(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            string Num(string name)
            {
                var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + name + "\"\\s*:\\s*(\\d+)");
                return m.Success ? m.Groups[1].Value : "0";
            }
            if (!json.Contains("\"input_tokens\"")) return null;
            return $"input {Num("input_tokens")}, cache read {Num("cache_read_input_tokens")}, cache write {Num("cache_creation_input_tokens")}, output {Num("output_tokens")}";
        }

        static Action SendApi(string body, Action<string, string> done, IDawPlatform host)
        {
            string key = ApiKey;
            if (key.Length == 0)
            {
                done(null, Loc.T("API キーが未設定です（Assist タブの「API キー」か環境変数 ", "No API key (API Key in the Assist tab, or the environment variable ") + EnvVar + Loc.T("）", ")"));
                return () => { };
            }

            var req = new UnityWebRequest(Endpoint, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" },
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = TimeoutSeconds,
            };
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("x-api-key", key);
            req.SetRequestHeader("anthropic-version", "2026-10-21");
            req.SetRequestHeader("anthropic-beta", "server-side-fallback-2026-07-01");
            req.SendWebRequest();

            bool finished = false;
            void Finish()
            {
                if (finished) return;
                finished = true;
                host.Update -= Poll;
                host.Unloading -= OnReload;
                req.Dispose();
            }

            // スクリプトの再読み込みで待ち手が消えるので、通信を止めて片付ける（done は呼ばない）
            void OnReload()
            {
                if (finished) return;
                req.Abort();
                Finish();
            }

            void Poll()
            {
                if (!req.isDone) return;
                string text = req.downloadHandler?.text;
                string error = string.IsNullOrEmpty(text) ? (req.error ?? Loc.T("通信に失敗しました", "The request failed")) : null;
                if (error == null && UsageLine(text) is string usage) UnityEngine.Debug.Log("[UniDAW] Claude " + usage);
                Finish();
                done(text, error);
            }

            host.Update += Poll;
            host.Unloading += OnReload;
            return OnReload;
        }
    }
}
