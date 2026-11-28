#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;

namespace UniDAW
{
    /// <summary>WebGL：ブラウザの Web Audio へ音を送る出口（Plugins/WebGL/UniDAWWebAudio.jslib）。</summary>
    internal sealed class WebAudioSink : IPcmSink
    {
        [DllImport("__Internal")] static extern int UniDAW_WebAudioOpen();
        [DllImport("__Internal")] static extern int UniDAW_WebAudioQueued();
        [DllImport("__Internal")] static extern void UniDAW_WebAudioPush(float[] interleaved, int frames);

        public WebAudioSink() => SampleRate = UniDAW_WebAudioOpen();

        public int SampleRate { get; }
        public int QueuedFrames => UniDAW_WebAudioQueued();
        public void Push(float[] interleaved, int frames) => UniDAW_WebAudioPush(interleaved, frames);
    }
}
#endif
