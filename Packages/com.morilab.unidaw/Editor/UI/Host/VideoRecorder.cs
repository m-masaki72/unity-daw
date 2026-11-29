using System;
using System.IO;
using System.Reflection;
using Unity.Collections;
using UniDAW.Composer;
using UnityEditor;
using UnityEditor.Media;
using UnityEditorInternal;
using UnityEngine;

namespace UniDAW.Editor
{
    /// <summary>
    /// 作曲画面が曲を頭から再生する様子を MP4（H.264 + AAC）に録る。SNS への共有用。
    /// 映像はウィンドウの画素をそのまま毎フレーム読み、音は曲をオフラインでレンダリングしたものを重ねる
    /// （画面の読み取りが遅れたフレームは直前の絵を繰り返すので、音と尺は常に正確）。
    /// 曲（または範囲）の終わりで自動で止まり、途中で停止すればそこまでを書き出す。フレームはメモリ上だけで扱う。
    /// 縦長（9:16）や曲名・クレジットの帯は、録った画面を CPU 上で 1 枚の絵に貼り合わせて作る。
    /// </summary>
    public sealed class VideoRecorder
    {
        public const int Fps = 30;
        public const int SampleRate = 48000;
        const int SamplesPerFrame = SampleRate / Fps;

        /// <summary>録画中のもの（同時に 1 本だけ）。</summary>
        public static VideoRecorder Current { get; private set; }

        readonly EditorWindow window;
        readonly ComposerSession session;
        readonly string path, tmpPath;
        readonly float[] audio;
        readonly int totalFrames;
        readonly int width, height;
        readonly VideoOptions options;
        readonly Layout layout;
        readonly Song song;
        MediaEncoder encoder;
        Texture2D frame;
        NativeArray<float> chunk;
        double start = -1;
        int written, captures;
        double captureSeconds;

        VideoRecorder(EditorWindow window, ComposerSession session, string path, float[] audio, VideoOptions options)
        {
            this.options = options;
            song = session.Song;
            this.window = window;
            this.session = session;
            this.path = path;
            this.audio = audio;
            tmpPath = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".recording.mp4");
            totalFrames = Math.Max(1, (audio.Length / 2 + SamplesPerFrame - 1) / SamplesPerFrame);

            // 大きさは録り始めの画面から決める
            float ppp = EditorGUIUtility.pixelsPerPoint;
            var content = window.rootVisualElement.worldBound;
            layout = Layout.Make(content.width * ppp, content.height * ppp, options.vertical, options.overlay);
            width = layout.width;
            height = layout.height;
        }

        /// <summary>動画の長辺の上限（SNS の 1080p 相当）。</summary>
        public const int MaxSide = 1920;

        static int Even(float v) => Math.Max(2, (int)v & ~1);

        /// <summary>録画を始める（曲を頭から再生する）。始められなければ理由を返す。</summary>
        public static string Begin(EditorWindow window, ComposerSession session, string path, VideoOptions options = null)
        {
            if (Current != null) return Loc.T("録画中ですわ", "Already recording");
            var song = session.Song;
            if (song == null || window == null) return Loc.T("曲がありませんわ", "No song");
            options ??= new VideoOptions();
            var audio = OfflineRenderer.RenderOrdersStereo(song, SampleRate, options.fromOrder, options.toOrder);
            var r = new VideoRecorder(window, session, path, audio, options);
            r.Open();
            Current = r;
            session.Transport.Stop();
            session.State.recording = false;
            session.Transport.PlayFromOrder(options.fromOrder);
            EditorApplication.update += r.Tick;
            session.Notify(Loc.T($"録画中… {r.totalFrames / Fps} 秒（停止で打ち切り）", $"Recording… {r.totalFrames / Fps} s (Stop to end early)"));
            return null;
        }

        void Open()
        {
            var video = new VideoTrackAttributes
            {
                frameRate = new MediaRational(Fps),
                width = (uint)width,
                height = (uint)height,
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
            };
            var sound = new AudioTrackAttributes
            {
                sampleRate = new MediaRational(SampleRate),
                channelCount = 2,
                language = "",
            };
            if (File.Exists(tmpPath)) File.Delete(tmpPath);
            encoder = new MediaEncoder(tmpPath, video, sound);
            frame = new Texture2D(width, height, TextureFormat.RGBA32, false);
            outRT = new RenderTexture(layout.winW, layout.winH, 0, RenderTextureFormat.ARGB32);
            if (!layout.Direct)
            {
                winTex = new Texture2D(layout.winW, layout.winH, TextureFormat.RGBA32, false);
                PaintBackground();
            }
            chunk = new NativeArray<float>(SamplesPerFrame * 2, Allocator.Persistent);
        }

        void Tick()
        {
            if (window == null) { Finish(false); return; }
            bool playing = session.Transport.IsPlaying;
            double now = EditorApplication.timeSinceStartup;
            if (start < 0)
            {
                // 再生が始まるのを待ってから時計を動かす
                if (!playing) return;
                start = now;
            }
            window.Repaint();

            int target = Math.Min(totalFrames, (int)((now - start) * Fps) + 1);
            if (!playing)
            {
                // 曲の終わり近くで止まったなら最後の絵で尺を埋める。それより前なら停止で打ち切り
                bool ended = target >= totalFrames - Fps / 2;
                if (ended) target = totalFrames;
                Write(target);
                Finish(true);
                return;
            }
            Write(target);
            if (written >= totalFrames) Finish(true);
        }

        void Write(int target)
        {
            if (target <= written) return;
            double c0 = EditorApplication.timeSinceStartup;
            Capture();
            captureSeconds += EditorApplication.timeSinceStartup - c0;
            captures++;
            while (written < target)
            {
                encoder.AddFrame(frame);
                int from = written * SamplesPerFrame * 2;
                for (int i = 0; i < chunk.Length; i++)
                    chunk[i] = from + i < audio.Length ? audio[from + i] : 0f;
                encoder.AddSamples(chunk);
                written++;
            }
        }

        // ウィンドウが載っているビュー（タブ帯込み）の画素を GPU 上で取る内部 API。無ければ画面から読む（遅い）
        static readonly FieldInfo ParentField = typeof(EditorWindow).GetField("m_Parent", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly Type GuiViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GUIView");
        static readonly MethodInfo GrabPixels = GuiViewType?.GetMethod("GrabPixels", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(RenderTexture), typeof(Rect) }, null);
        static readonly PropertyInfo ScreenPosition = GuiViewType?.GetProperty("screenPosition", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        RenderTexture viewRT, outRT;
        Texture2D screenTex, winTex;

        void Capture()
        {
            float ppp = EditorGUIUtility.pixelsPerPoint;
            // 画面のうち作曲画面の部分（ビュー内の位置。ビューは上にタブ帯がある）
            var content = window.rootVisualElement.worldBound;
            var view = ParentField?.GetValue(window);
            Texture source;
            Vector2 scale, offset;
            if (view != null && GrabPixels != null && ScreenPosition != null && GuiViewType.IsInstanceOfType(view))
            {
                var vr = (Rect)ScreenPosition.GetValue(view);
                int vw = Mathf.RoundToInt(vr.width * ppp), vh = Mathf.RoundToInt(vr.height * ppp);
                if (viewRT == null || viewRT.width != vw || viewRT.height != vh)
                {
                    if (viewRT != null) UnityEngine.Object.DestroyImmediate(viewRT);
                    viewRT = new RenderTexture(vw, vh, 0, RenderTextureFormat.ARGB32);
                }
                GrabPixels.Invoke(view, new object[] { viewRT, new Rect(0, 0, vw, vh) });
                // 取れた画像は上から下へ並ぶ（行 0 = ビューの上端）ので、切り抜きと同時に上下を返す
                float top = content.y / vr.height, h = content.height / vr.height;
                scale = new Vector2(content.width / vr.width, -h);
                offset = new Vector2(content.x / vr.width, top + h);
                source = viewRT;
            }
            else
            {
                int cw = Mathf.Max(2, Mathf.RoundToInt(content.width * ppp)), ch = Mathf.Max(2, Mathf.RoundToInt(content.height * ppp));
                var pos = window.position;
                var pixels = InternalEditorUtility.ReadScreenPixel(new Vector2(pos.x * ppp, pos.y * ppp), cw, ch);
                if (screenTex == null || screenTex.width != cw || screenTex.height != ch)
                {
                    if (screenTex != null) UnityEngine.Object.DestroyImmediate(screenTex);
                    screenTex = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
                }
                screenTex.SetPixels(pixels);
                screenTex.Apply(false);
                source = screenTex;
                scale = Vector2.one;
                offset = Vector2.zero;
            }

            // 切り抜き・上下反転・縮小を 1 回の Blit で
            Graphics.Blit(source, outRT, scale, offset);
            var prev = RenderTexture.active;
            RenderTexture.active = outRT;
            var dst = layout.Direct ? frame : winTex;
            dst.ReadPixels(new Rect(0, 0, layout.winW, layout.winH), 0, 0, false);
            RenderTexture.active = prev;
            if (!layout.Direct)
            {
                // 画面を枠の中へ行ごとに写す（どちらも下の行から並ぶ）
                var src = winTex.GetRawTextureData<Color32>();
                var all = frame.GetRawTextureData<Color32>();
                for (int y = 0; y < layout.winH; y++)
                    NativeArray<Color32>.Copy(src, y * layout.winW, all, (layout.winY + y) * width + layout.winX, layout.winW);
            }
            frame.Apply(false);
        }

        void Finish(bool keep)
        {
            EditorApplication.update -= Tick;
            Debug.Log($"[UniDAW] video: {written} frames, {captures} captures, {(captures > 0 ? captureSeconds / captures * 1000 : 0):0.0} ms per capture");
            Current = null;
            encoder?.Dispose();
            encoder = null;
            if (chunk.IsCreated) chunk.Dispose();
            foreach (var o in new UnityEngine.Object[] { frame, winTex, outRT, viewRT, screenTex })
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
            if (session.Transport.IsPlaying) session.Transport.Stop();

            if (!keep || written == 0)
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
                session.Notify(Loc.T("録画を中止しましたわ", "Recording cancelled"));
                return;
            }
            try
            {
                AtomicFile.Commit(tmpPath, path);
                session.Notify(Loc.T($"動画を書き出しましたわ（{written / (float)Fps:0.0} 秒）: {path}", $"Exported video ({written / (float)Fps:0.0} s): {path}"));
            }
            catch (Exception ex)
            {
                session.Notify(Loc.T("動画を書き出せませんでしたわ… ", "Could not export the video… ") + ex.Message);
            }
        }

        static readonly Color32 Background = new Color32(18, 18, 26, 255);
        static readonly Color32 TitleColor = new Color32(240, 240, 248, 255);
        static readonly Color32 CreditColor = new Color32(160, 160, 182, 255);

        /// <summary>背景と帯の文字を 1 回だけ描く（毎フレーム書き換えるのは画面の枠の中だけ）。</summary>
        void PaintBackground()
        {
            var px = new Color32[width * height];
            for (int i = 0; i < px.Length; i++) px[i] = Background;
            if (options.overlay && song != null && layout.band > 0)
            {
                int top = layout.winY + layout.winH;
                int titleSize = options.vertical ? 72 : Math.Max(12, layout.band / 2);
                int creditSize = options.vertical ? 40 : Math.Max(10, layout.band * 2 / 5);
                int maxW = width * 9 / 10;
                OverlayText.Draw(px, width, height, string.IsNullOrWhiteSpace(song.title) ? song.name : song.title.Trim(), titleSize, (top + height) / 2, TitleColor, maxW);
                OverlayText.Draw(px, width, height, VideoOptions.Credit(song), creditSize, layout.winY / 2, CreditColor, maxW);
            }
            frame.SetPixels32(px);
        }

        /// <summary>動画の大きさと、その中の画面の枠（画素は下の行から数える）。</summary>
        public readonly struct Layout
        {
            public readonly int width, height, winX, winY, winW, winH;
            /// <summary>曲名・クレジットを入れる上下の帯の高さ（無ければ 0）。</summary>
            public readonly int band;

            Layout(int width, int height, int winX, int winY, int winW, int winH, int band)
            {
                this.width = width; this.height = height;
                this.winX = winX; this.winY = winY; this.winW = winW; this.winH = winH;
                this.band = band;
            }

            /// <summary>画面がそのまま動画の 1 枚になる（貼り合わせ不要）。</summary>
            public bool Direct => winX == 0 && winY == 0 && winW == width && winH == height;

            public const int VerticalWidth = 1080, VerticalHeight = 1920;
            /// <summary>横長で帯を付けるときの帯の高さ（画面の高さに対する割合）。</summary>
            public const float BandRatio = 0.1f;
            /// <summary>縦長で帯に最低限残す高さ。</summary>
            public const int VerticalMinBand = 200;

            /// <param name="w">画面の幅（画素）。</param>
            /// <param name="h">画面の高さ（画素）。</param>
            public static Layout Make(float w, float h, bool vertical, bool overlay)
            {
                w = Mathf.Max(2, w);
                h = Mathf.Max(2, h);
                if (vertical)
                {
                    int W = VerticalWidth, H = VerticalHeight;
                    int reserve = overlay ? VerticalMinBand * 2 : 0;
                    float k = Mathf.Min(W / w, (H - reserve) / h);
                    int ww = Even(w * k), wh = Even(h * k);
                    int y = (H - wh) / 2;
                    return new Layout(W, H, (W - ww) / 2, y, ww, wh, overlay ? y : 0);
                }
                float bands = overlay ? 1 + 2 * BandRatio : 1;
                float s = Mathf.Min(1f, MaxSide / Mathf.Max(w, h * bands));
                int cw = Even(w * s), ch = Even(h * s);
                int band = overlay ? Even(ch * BandRatio) : 0;
                return new Layout(cw, ch + 2 * band, 0, band, cw, ch, band);
            }
        }

        /// <summary>
        /// OS のフォントで文字を画素の配列に書く。動的フォントの文字の絵（GPU 上）を 1 度だけ読み戻し、CPU で貼る。
        /// </summary>
        static class OverlayText
        {
            const FontStyle Style = FontStyle.Bold;
            static Font font;

            static Font Font => font != null ? font : (font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo UI", "Meiryo", "Arial" }, 32));

            static int Measure(Font f, string text, int size)
            {
                int w = 0;
                foreach (char c in text)
                    if (f.GetCharacterInfo(c, out var ci, size, Style)) w += ci.advance;
                return w;
            }

            /// <summary>中央揃えで書く。centerY は文字の高さの中心（下から数えた行）。幅が maxWidth を超えるなら縮める。</summary>
            public static void Draw(Color32[] px, int w, int h, string text, int size, int centerY, Color32 color, int maxWidth)
            {
                if (string.IsNullOrEmpty(text)) return;
                var f = Font;
                f.RequestCharactersInTexture(text, size, Style);
                int tw = Measure(f, text, size);
                if (tw > maxWidth && tw > 0)
                {
                    size = Math.Max(8, size * maxWidth / tw);
                    f.RequestCharactersInTexture(text, size, Style);
                    tw = Measure(f, text, size);
                }
                var atlasTex = f.material != null ? f.material.mainTexture : null;
                if (atlasTex == null) return;
                int aw = atlasTex.width, ah = atlasTex.height;
                var atlas = ReadBack(atlasTex);

                int minY = int.MaxValue, maxY = int.MinValue;
                foreach (char c in text)
                    if (f.GetCharacterInfo(c, out var ci, size, Style) && ci.maxY > ci.minY)
                    {
                        minY = Math.Min(minY, ci.minY);
                        maxY = Math.Max(maxY, ci.maxY);
                    }
                if (minY > maxY) return;
                int baseline = centerY - (minY + maxY) / 2;
                int x = (w - tw) / 2;
                foreach (char c in text)
                {
                    if (!f.GetCharacterInfo(c, out var ci, size, Style)) continue;
                    int gw = ci.maxX - ci.minX, gh = ci.maxY - ci.minY;
                    for (int gy = 0; gy < gh; gy++)
                    {
                        int py = baseline + ci.minY + gy;
                        if (py < 0 || py >= h) continue;
                        float fy = (gy + 0.5f) / gh;
                        for (int gx = 0; gx < gw; gx++)
                        {
                            int pxX = x + ci.minX + gx;
                            if (pxX < 0 || pxX >= w) continue;
                            float fx = (gx + 0.5f) / gw;
                            var uv = Vector2.Lerp(Vector2.Lerp(ci.uvBottomLeft, ci.uvBottomRight, fx), Vector2.Lerp(ci.uvTopLeft, ci.uvTopRight, fx), fy);
                            int ax = Mathf.Clamp((int)(uv.x * aw), 0, aw - 1), ay = Mathf.Clamp((int)(uv.y * ah), 0, ah - 1);
                            int a = atlas[ay * aw + ax].a;
                            if (a == 0) continue;
                            ref var d = ref px[py * w + pxX];
                            d = Color32.Lerp(d, color, a / 255f);
                        }
                    }
                    x += ci.advance;
                }
            }

            /// <summary>GPU 上のテクスチャを画素の配列に読み戻す（メモリ上だけ）。</summary>
            static Color32[] ReadBack(Texture tex)
            {
                var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                var prev = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0, false);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                var data = copy.GetPixels32();
                UnityEngine.Object.DestroyImmediate(copy);
                return data;
            }
        }

        /// <summary>ウィンドウを閉じるときなど：書きかけを捨てて止める。</summary>
        public static void Abort() => Current?.Finish(false);
    }
}
