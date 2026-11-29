// ObjectSoundFeedback.cs —— Prototype C：物件声音反馈（通用，不绑定乐器）
// 任何物件只要在 ObjectSoundCatalog 里登记了音频，就能在下面两种时机发声：
//   ① 触碰 / 被推动：OnCollisionEnter 只认运动学刚体（恐龙本体 / 测试推手），响一次（带冷却）；
//   ② 被玩耍：DinoCController 调 BeginPlayFeedback，期间按随机间隔循环发声。
// 每次发声随机 pitch，可选 localScale 弹弹动画（touch / play 可分别开关）。
// 音频统一从 Resources/Audio/ObjectSe/<clipName> 读取。
//
// 以后要给桌子加「推动音」：把 table.mp3 放进 Assets/Resources/Audio/ObjectSe/，
// 再在 ObjectSoundCatalog 里加一行 { "table", new SoundProfile("table", playable: false) }，
// 不需要改行为装配、恐龙控制器或这个组件。

using System.Collections.Generic;
using UnityEngine;

namespace PrototypeC
{
    [DisallowMultipleComponent]
    public class ObjectSoundFeedback : MonoBehaviour
    {
        [Header("① 触碰 / 被推动")]
        [Tooltip("被恐龙碰到 / 推动时播放的音效；留空则回退到 playClip")]
        public AudioClip touchClip;

        [Tooltip("触碰音的随机音高范围（1 = 原音）")]
        public Vector2 touchPitchRange = new Vector2(0.96f, 1.04f);

        [Tooltip("触碰音音量（0~1）")]
        [Range(0f, 1f)] public float touchVolume = 0.8f;

        [Tooltip("两次触碰音的最小间隔（秒）")]
        public float touchCooldown = 0.18f;

        [Tooltip("触碰时是否做弹弹动画（家具类建议关闭）")]
        public bool bounceOnTouch = false;

        [Header("② 被玩耍时循环发声")]
        [Tooltip("被 Play 行为玩耍时循环播放的音效；留空则只响应触碰")]
        public AudioClip playClip;

        [Tooltip("玩耍音的随机音高范围（1 = 原音）")]
        public Vector2 playPitchRange = new Vector2(0.92f, 1.08f);

        [Tooltip("玩耍音音量（0~1）")]
        [Range(0f, 1f)] public float playVolume = 0.85f;

        [Tooltip("玩耍音之间的随机间隔范围（秒）")]
        public Vector2 playIntervalRange = new Vector2(0.42f, 0.85f);

        [Tooltip("玩耍发声时是否做弹弹动画")]
        public bool bounceOnPlay = true;

        [Header("③ 弹弹动画")]
        [Tooltip("弹跳时最大的等比放大倍数（1.16 = 放大 16%）")]
        public float bounceScale = 1.16f;

        [Tooltip("一次弹跳的总时长（秒）")]
        public float bounceDuration = 0.26f;

        private AudioSource _source;
        private ObjectDropIn _drop;

        private float _nextTouchAt;
        private float _nextPlayAt;
        private float _engagedUntil;

        private Vector3 _baseScale = Vector3.one;
        private bool _bouncing;
        private float _bounceT;

        /// <summary>被恐龙玩耍期间调用：这段时间内按随机间隔持续发声。重复调用只延长结束时间。</summary>
        public void BeginPlayFeedback(float seconds)
        {
            if (playClip == null && touchClip == null) return;

            float until = Time.time + Mathf.Max(0.5f, seconds);
            if (until <= _engagedUntil) return;

            _engagedUntil = until;
            if (_nextPlayAt < Time.time) _nextPlayAt = Time.time + Random.Range(0.05f, 0.2f);
        }

        /// <summary>结束玩耍：立刻停止循环发声。</summary>
        public void EndPlayFeedback()
        {
            _engagedUntil = 0f;
        }

        /// <summary>立刻播放一次触碰音（受冷却约束）。碰撞、手动测试都可以调。</summary>
        public void PlayTouchFeedback()
        {
            AudioClip clip = touchClip != null ? touchClip : playClip;
            if (clip == null || Time.time < _nextTouchAt) return;

            _nextTouchAt = Time.time + Mathf.Max(0.05f, touchCooldown);
            PlayClip(clip, touchVolume, touchPitchRange);
            if (bounceOnTouch) StartBounce();
        }

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _drop = GetComponent<ObjectDropIn>();
            _baseScale = transform.localScale;
        }

        private void OnDisable()
        {
            _engagedUntil = 0f;
            if (_bouncing)
            {
                transform.localScale = _baseScale;
                _bouncing = false;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            // 只认运动学刚体（恐龙本体 / 测试推手）；地面等静态碰撞体没有刚体，直接忽略。
            // 恐龙是直接写 transform 移动的，relativeVelocity 往往很小，这里不按速度过滤。
            if (collision.rigidbody == null || !collision.rigidbody.isKinematic) return;
            PlayTouchFeedback();
        }

        private void Update()
        {
            if (Time.time < _engagedUntil && Time.time >= _nextPlayAt) PlayOnePlayNote();
            UpdateBounce(Time.deltaTime);
        }

        /// <summary>玩耍循环里的一次发声。</summary>
        private void PlayOnePlayNote()
        {
            AudioClip clip = playClip != null ? playClip : touchClip;
            if (clip == null) return;

            _nextPlayAt = Time.time + Random.Range(
                Mathf.Min(playIntervalRange.x, playIntervalRange.y),
                Mathf.Max(playIntervalRange.x, playIntervalRange.y));
            PlayClip(clip, playVolume, playPitchRange);
            if (bounceOnPlay) StartBounce();
        }

        private void PlayClip(AudioClip clip, float volume, Vector2 pitchRange)
        {
            if (clip == null) return;

            if (_source == null) _source = GetComponent<AudioSource>();
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;   // 2D：原型阶段保证任何位置都听得到
            _source.pitch = Random.Range(
                Mathf.Min(pitchRange.x, pitchRange.y),
                Mathf.Max(pitchRange.x, pitchRange.y));
            _source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private void StartBounce()
        {
            // 落地形变还没收尾时不抢 localScale，等它结束（声音照常响）
            if (_drop != null && _drop.enabled) return;

            _bouncing = true;
            _bounceT = 0f;
        }

        private void UpdateBounce(float dt)
        {
            if (!_bouncing) return;

            _bounceT += dt / Mathf.Max(0.05f, bounceDuration);
            if (_bounceT >= 1f)
            {
                transform.localScale = _baseScale;
                _bouncing = false;
                return;
            }

            // 正弦弹跳 × 指数衰减：先放大、再略压回、最后精确复原
            float amplitude = Mathf.Max(0f, bounceScale - 1f);
            float e = Mathf.Sin(_bounceT * Mathf.PI * 2f) * Mathf.Exp(-3.2f * _bounceT);
            transform.localScale = _baseScale * (1f + amplitude * e);
        }
    }

    /// <summary>
    /// 物件声音登记表：规范化物件 id → 音频名 + 是否支持「玩耍循环」。
    /// 现在只登记四个乐器；以后桌子要推动音，加一行并放入同名音频即可。
    /// </summary>
    internal static class ObjectSoundCatalog
    {
        private const string ResourceFolder = "Audio/ObjectSe/";

        private sealed class SoundProfile
        {
            public readonly string clipName;
            public readonly bool playable;   // true：被 Play 玩耍时循环发声 + 弹跳；false：只响应触碰

            public SoundProfile(string clipName, bool playable)
            {
                this.clipName = clipName;
                this.playable = playable;
            }
        }

        private static readonly Dictionary<string, SoundProfile> Profiles =
            new Dictionary<string, SoundProfile>
            {
                { "piano",  new SoundProfile("piano",  true) },
                { "drum",   new SoundProfile("drum",   true) },
                { "guitar", new SoundProfile("guitar", true) },
                { "bass",   new SoundProfile("bass",   true) },

                // 家具 / 其他物件示例（音频就位后取消注释）：
                // { "table", new SoundProfile("table", playable: false) },
            };

        /// <summary>命中登记表时挂 ObjectSoundFeedback 并载入音频；其它物件直接返回 false。</summary>
        public static bool TryAttach(GameObject instance, ObjectSpec spec)
        {
            if (instance == null || spec == null) return false;
            if (!Profiles.TryGetValue(spec.NormalizedId, out SoundProfile profile)) return false;

            AudioClip clip = Resources.Load<AudioClip>(ResourceFolder + profile.clipName);
            if (clip == null)
            {
                Debug.LogWarning($"[PrototypeC] 物件 {spec.objectName} 找不到音频 Resources/{ResourceFolder}{profile.clipName}，" +
                                 "请确认文件已放在 Assets/Resources/Audio/ObjectSe/ 下");
                return false;
            }

            var feedback = instance.GetComponent<ObjectSoundFeedback>();
            if (feedback == null) feedback = instance.AddComponent<ObjectSoundFeedback>();

            feedback.touchClip = clip;
            feedback.playClip = profile.playable ? clip : null;
            feedback.bounceOnTouch = profile.playable;
            feedback.bounceOnPlay = profile.playable;

            Debug.Log($"[PrototypeC] 声音反馈装配：{spec.objectName}（{spec.NormalizedId}）→ {profile.clipName}" +
                      $"（{(profile.playable ? "触碰 + 玩耍" : "仅触碰")}）");
            return true;
        }
    }
}
