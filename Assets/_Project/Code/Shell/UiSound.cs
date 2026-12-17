using System;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Shell
{
    /// <summary>
    /// 界面音效占位实现：启动时用 PCM 合成一声短促的「咔哒」点击声，
    /// 不需要外部音频素材；场景里没有 AudioListener 时自动补一个。
    /// </summary>
    public static class UiSound
    {
        private static AudioSource _source;
        private static AudioClip _click;
        private static bool _failed;

        public static void PlayClick()
        {
            if (_failed) return;

            try
            {
                Ensure();
                if (_source != null && _click != null)
                    _source.PlayOneShot(_click, 0.55f);
            }
            catch (Exception e)
            {
                _failed = true;
                SecureLog.Warn("[Sound] 播放点击音效失败: " + e.Message);
            }
        }

        private static void Ensure()
        {
            if (_source != null) return;

            var go = new GameObject("DeniaUiAudio");
            UnityEngine.Object.DontDestroyOnLoad(go);

            if (UnityEngine.Object.FindFirstObjectByType<AudioListener>() == null)
                go.AddComponent<AudioListener>();

            _source = go.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.volume = 1f;
            _source.ignoreListenerPause = true;

            _click = BuildClickClip();
        }

        /// <summary>合成「咔哒」：按下瞬态（亮而短）+ 30ms 后的回弹瞬态（稍暗稍轻）。</summary>
        private static AudioClip BuildClickClip()
        {
            const int rate = 44100;
            const float duration = 0.075f;
            var count = Mathf.CeilToInt(rate * duration);
            var data = new float[count];

            uint seed = 0x9E3779B9u;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)rate;
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                var noise = (seed & 0xFFFF) / 32768f - 1f;

                var s = 0f;
                if (t < 0.022f)
                {
                    var e = Mathf.Exp(-t / 0.0038f);
                    s += noise * e * 0.55f;
                    s += Mathf.Sin(2f * Mathf.PI * 2300f * t) * Mathf.Exp(-t / 0.0022f) * 0.45f;
                    s += Mathf.Sin(2f * Mathf.PI * 900f * t) * Mathf.Exp(-t / 0.0045f) * 0.25f;
                }

                const float t2 = 0.030f;
                if (t >= t2 && t < t2 + 0.04f)
                {
                    var tt = t - t2;
                    var e = Mathf.Exp(-tt / 0.0042f);
                    s += noise * e * 0.30f;
                    s += Mathf.Sin(2f * Mathf.PI * 1700f * tt) * Mathf.Exp(-tt / 0.0026f) * 0.28f;
                }

                // 首尾 1ms 淡入淡出，防爆音
                var fade = Mathf.Min(1f, i / (rate * 0.001f)) *
                           Mathf.Min(1f, (count - 1 - i) / (rate * 0.001f));
                data[i] = Mathf.Clamp(s * 0.55f * fade, -1f, 1f);
            }

            var clip = AudioClip.Create("denia_click", count, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
