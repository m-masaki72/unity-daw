// UniDAW：WebGL で OnAudioFilterRead が使えないため、C# がメインスレッドで作った音をここで鳴らす。
// リングバッファ（ステレオ 1 秒分）に溜め、ScriptProcessorNode が取り出す。
// AudioContext は Unity のもの（WEBAudio.audioContext）があれば共有し、なければ作って最初の操作で resume する。
var UniDAWWebAudio = {
  $UniDAW: {
    ctx: null,
    node: null,
    ring: null,
    size: 0,
    read: 0,
    queued: 0
  },

  UniDAW_WebAudioOpen__deps: ['$UniDAW'],
  UniDAW_WebAudioOpen: function () {
    var U = UniDAW;
    if (U.ctx) return U.ctx.sampleRate | 0;
    var AC = window.AudioContext || window.webkitAudioContext;
    if (!AC) return 48000;
    U.ctx = (typeof WEBAudio !== 'undefined' && WEBAudio.audioContext) ? WEBAudio.audioContext : new AC();
    U.size = U.ctx.sampleRate | 0; // 1 秒分のフレーム（ring は左右で 2 倍）
    U.ring = new Float32Array(U.size * 2);
    U.node = U.ctx.createScriptProcessor(1024, 0, 2);
    U.node.onaudioprocess = function (ev) {
      var out = ev.outputBuffer, l = out.getChannelData(0), r = out.getChannelData(1);
      for (var i = 0; i < l.length; i++) {
        if (U.queued > 0) {
          var p = U.read * 2;
          l[i] = U.ring[p];
          r[i] = U.ring[p + 1];
          U.read = (U.read + 1) % U.size;
          U.queued--;
        } else {
          l[i] = 0;
          r[i] = 0;
        }
      }
    };
    U.node.connect(U.ctx.destination);
    var resume = function () {
      if (U.ctx.state !== 'running') U.ctx.resume();
    };
    ['pointerdown', 'keydown', 'touchstart'].forEach(function (t) {
      window.addEventListener(t, resume, { capture: true });
    });
    resume();
    return U.ctx.sampleRate | 0;
  },

  UniDAW_WebAudioQueued__deps: ['$UniDAW'],
  UniDAW_WebAudioQueued: function () {
    var U = UniDAW;
    // 止まっている（自動再生の制限で resume 前）間は溜め続けないよう満杯と答える
    if (!U.ctx || U.ctx.state !== 'running') return U.size;
    return U.queued;
  },

  UniDAW_WebAudioPush__deps: ['$UniDAW'],
  UniDAW_WebAudioPush: function (ptr, frames) {
    var U = UniDAW;
    if (!U.ring) return;
    var src = ptr >> 2;
    for (var i = 0; i < frames; i++) {
      if (U.queued >= U.size) break; // あふれた分は捨てる
      var w = ((U.read + U.queued) % U.size) * 2;
      U.ring[w] = HEAPF32[src + i * 2];
      U.ring[w + 1] = HEAPF32[src + i * 2 + 1];
      U.queued++;
    }
  }
};

autoAddDeps(UniDAWWebAudio, '$UniDAW');
mergeInto(LibraryManager.library, UniDAWWebAudio);
