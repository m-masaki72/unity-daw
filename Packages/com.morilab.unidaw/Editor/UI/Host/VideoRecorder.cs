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
    /// 曲の終わりで自動で止まり、途中で停止すればそこまでを書き出す。フレームはメモリ上だけで扱う。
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
        MediaEncoder encoder;
        Texture2D frame;
        NativeArray<float> chunk;
        double start = -1;
        int written, captures;
        double captureSeconds;

        VideoRecorder(EditorWindow window, ComposerSession session, string path, float[] audio)
        {
            this.window = window;
            this.session = session;
            this.path = path;
            this.audio = audio;
            tmpPath = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".recording.mp4");
            totalFrames = Math.Max(1, (audio.Length / 2 + SamplesPerFrame - 1) / SamplesPerFrame);

            // 大きさは録り始めの画面（長辺 MaxSide まで縮める。H.264 なので偶数）
            float ppp = EditorGUIUtility.pixelsPerPoint;
            var content = window.rootVisualElement.worldBound;
            float w = content.width * ppp, h = content.height * ppp;
            float k = Mathf.Min(1f, MaxSide / Mathf.Max(w, h));
            width = Even(w * k);
            height = Even(h * k);
        }

        /// <summary>動画の長辺の上限（SNS の 1080p 相当）。</summary>
        public const int MaxSide = 1920;

        static int Even(float v) => Math.Max(2, (int)v & ~1);

        /// <summary>録画を始める（曲を頭から再生する）。始められなければ理由を返す。</summary>
        public static string Begin(EditorWindow window, ComposerSession session, string path)
        {
            if (Current != null) return Loc.T("録画中ですわ", "Already recording");
            var song = session.Song;
            if (song == null || window == null) return Loc.T("曲がありませんわ", "No song");
            var audio = ChipEngine.RenderSongStereo(song, SampleRate);
            var r = new VideoRecorder(window, session, path, audio);
            r.Open();
            Current = r;
            session.Transport.Stop();
            session.State.recording = false;
            session.Transport.PlayFromOrder(0);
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
            outRT = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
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
        Texture2D screenTex;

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
            frame.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            frame.Apply(false);
            RenderTexture.active = prev;
        }

        void Finish(bool keep)
        {
            EditorApplication.update -= Tick;
            Debug.Log($"[UniDAW] video: {written} frames, {captures} captures, {(captures > 0 ? captureSeconds / captures * 1000 : 0):0.0} ms per capture");
            Current = null;
            encoder?.Dispose();
            encoder = null;
            if (chunk.IsCreated) chunk.Dispose();
            foreach (var o in new UnityEngine.Object[] { frame, outRT, viewRT, screenTex })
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

        /// <summary>ウィンドウを閉じるときなど：書きかけを捨てて止める。</summary>
        public static void Abort() => Current?.Finish(false);
    }
}
