// DinoPushLimiter.cs —— Prototype C：限制恐龙「一次接触」的推动距离，并在推动时给物件加发光描边
// 不改变碰撞体 / 刚体配置，也不接管恐龙移动：
//   · 恐龙是运动学刚体，本来就不会被挡住（可以从物件旁穿过）；
//   · 接触开始时记录起点，位移达到上限（或超时）就把 X 锁住，物件停在原地，恐龙继续走过去；
//   · 恐龙离开接触后解锁，下一次接触重新计数——所以不会被一路推到画面边缘；
//   · 推动期间把卡通描边加粗 + 换亮色（发光感），离开接触后停留 linger 秒再还原。
// 只处理运动学刚体（恐龙本体 / 测试推手）的接触；地面、其他静态碰撞体不受影响。

using System.Collections.Generic;
using UnityEngine;

namespace PrototypeC
{
    [DisallowMultipleComponent]
    public class DinoPushLimiter : MonoBehaviour
    {
        [Header("单次推动上限")]
        [Tooltip("一次接触最多把物件推动的距离（米）；达到后锁住，等恐龙离开才解锁")]
        public float maxPushDistance = 0.7f;

        [Tooltip("一次接触最多持续推动的时间（秒）：到点也会锁住（防止原地磨蹭时被慢慢顶走）")]
        public float maxPushSeconds = 1.2f;

        [Tooltip("推满一次后的冷却（秒）：冷却内即使再次接触也不推")]
        public float pushCooldown = 1f;

        [Tooltip("推满后要等推手离开这么远（米，水平）才允许下一次推动，避免恐龙一路走一路分段推")]
        public float reengageDistance = 0.6f;

        [Header("推动描边")]
        [Tooltip("被推动时的描边宽度（px，卡通 shader 的 _OutlineWidth）")]
        public float highlightOutlineWidth = 2.8f;

        [Tooltip("被推动时的描边颜色：可以填 >1 的 HDR 亮色做出发光感")]
        public Color highlightOutlineColor = new Color(2f, 1.6f, 0.55f, 1f);

        [Tooltip("结束推动后描边多停留一会儿（秒），避免接触抖动导致描边闪烁")]
        public float highlightLingerSeconds = 0.15f;

        private Rigidbody _body;
        private bool _engaged;
        private bool _capped;
        private float _startX;
        private float _engagedAt;
        private float _highlightUntil;

        private Transform _pusher;          // 当前接触的推手（恐龙 / 测试推手）
        private Transform _suppressPusher;  // 上次推满时记录的推手：走远之前不允许再次推动
        private float _cooldownUntil;       // 推满后的冷却截止时间

        private readonly List<Material> _materials = new List<Material>();
        private readonly List<float> _widths = new List<float>();
        private readonly List<Color> _colors = new List<Color>();
        private bool _materialsCached;
        private bool _highlightApplied;

        public void Init(Rigidbody body, float distance, float seconds, float outlineWidth, Color outlineColor,
            float cooldown = 1f, float reengage = 0.6f)
        {
            _body = body != null ? body : GetComponent<Rigidbody>();
            maxPushDistance = Mathf.Max(0.05f, distance);
            maxPushSeconds = Mathf.Max(0.1f, seconds);
            highlightOutlineWidth = Mathf.Max(0f, outlineWidth);
            highlightOutlineColor = outlineColor;
            pushCooldown = Mathf.Max(0f, cooldown);
            reengageDistance = Mathf.Max(0.05f, reengage);
        }

        private void Awake()
        {
            if (_body == null) _body = GetComponent<Rigidbody>();
        }

        private void OnDisable()
        {
            _engaged = false;
            ReleaseXLock();
            RestoreHighlight();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsPusher(collision.rigidbody) || _body == null) return;

            _pusher = collision.transform;

            // 推满过：冷却内 / 推手还没走远 → 不再推（否则恐龙一路走会分段把物件顶到边缘）
            if (Time.time < _cooldownUntil) return;
            if (_suppressPusher != null && HorizontalSeparation(_suppressPusher) < reengageDistance) return;

            if (!_engaged)
            {
                _engaged = true;
                _capped = false;
                _startX = _body.position.x;
                _engagedAt = Time.time;
            }

            _highlightUntil = float.MaxValue;
            ApplyHighlight();
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!IsPusher(collision.rigidbody) || !_engaged) return;
            _highlightUntil = float.MaxValue;
        }

        private void OnCollisionExit(Collision collision)
        {
            if (!IsPusher(collision.rigidbody)) return;

            _engaged = false;
            _capped = false;
            ReleaseXLock();
            _highlightUntil = Time.time + Mathf.Max(0f, highlightLingerSeconds);
        }

        private void FixedUpdate()
        {
            if (!_engaged || _capped || _body == null) return;

            float traveled = Mathf.Abs(_body.position.x - _startX);
            bool tooFar = traveled >= maxPushDistance;
            bool tooLong = Time.time - _engagedAt >= maxPushSeconds;
            if (!tooFar && !tooLong) return;

            _capped = true;

            Vector3 v = _body.linearVelocity;
            v.x = 0f;
            v.z = 0f;
            _body.linearVelocity = v;

            // 只加自己这一位（X），不覆盖台阶闸对 Y 的锁定
            _body.constraints |= RigidbodyConstraints.FreezePositionX;

            // 推满后进入冷却：等推手离开 reengageDistance 才允许下一次推动
            _suppressPusher = _pusher;
            _cooldownUntil = Time.time + Mathf.Max(0f, pushCooldown);
        }

        private void Update()
        {
            if (_highlightApplied && !_engaged && Time.time >= _highlightUntil)
                RestoreHighlight();

            // 推手走远后解除抑制，下一次接触才算新的推动
            if (_suppressPusher != null && HorizontalSeparation(_suppressPusher) >= reengageDistance)
                _suppressPusher = null;
        }

        private float HorizontalSeparation(Transform pusher)
        {
            if (pusher == null || _body == null) return float.MaxValue;
            return Mathf.Abs(pusher.position.x - _body.position.x);
        }

        /// <summary>只认运动学刚体（恐龙本体 / 测试推手）；地面等静态碰撞体不带刚体，直接忽略。</summary>
        private static bool IsPusher(Rigidbody other) => other != null && other.isKinematic;

        private void ReleaseXLock()
        {
            if (_body == null) return;
            if ((_body.constraints & RigidbodyConstraints.FreezePositionX) != 0)
                _body.constraints &= ~RigidbodyConstraints.FreezePositionX;
        }

        // —— 描边（只操作运行时材质的卡通描边参数，不写回缓存、不影响其它物件）——

        private void ApplyHighlight()
        {
            CacheMaterials();
            if (_highlightApplied || _materials.Count == 0) return;

            _highlightApplied = true;
            for (int i = 0; i < _materials.Count; i++)
            {
                Material m = _materials[i];
                if (m == null) continue;
                m.SetFloat("_OutlineWidth", highlightOutlineWidth);
                if (m.HasProperty("_OutlineColor")) m.SetColor("_OutlineColor", highlightOutlineColor);
            }
        }

        private void RestoreHighlight()
        {
            if (!_highlightApplied) return;
            _highlightApplied = false;

            for (int i = 0; i < _materials.Count; i++)
            {
                Material m = _materials[i];
                if (m == null) continue;
                if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", _widths[i]);
                if (m.HasProperty("_OutlineColor")) m.SetColor("_OutlineColor", _colors[i]);
            }
        }

        private void CacheMaterials()
        {
            if (_materialsCached) return;
            _materialsCached = true;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;

                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material m = materials[i];
                    if (m == null || !m.HasProperty("_OutlineWidth")) continue;   // 非卡通材质跳过
                    if (_materials.Contains(m)) continue;                          // 同一材质被多个 Renderer 共用

                    _materials.Add(m);
                    _widths.Add(m.GetFloat("_OutlineWidth"));
                    _colors.Add(m.HasProperty("_OutlineColor") ? m.GetColor("_OutlineColor") : Color.black);
                }
            }
        }
    }
}
