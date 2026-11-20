// -----------------------------------------------------------------------------
//  GTM300ArTarget.cs
//  공간에 떠 있는 홀로그램 오브젝트 1개의 거동을 담당합니다.
//   - 가만히 있어도 천천히 회전 + 위아래로 부유 (살아있는 느낌)
//   - 시선이 올라오면 밝아지고 살짝 커짐
//   - 일정 시간 응시하면 "활성화" (색이 고정되고 회전이 빨라짐)
//
//  Unlit 머티리얼 + 검은 배경을 전제로 합니다. Optical See-Through 에서는
//  검은색이 투명하게 보이므로 밝은 단색이 홀로그램처럼 보입니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    [RequireComponent(typeof(Renderer))]
    public class GTM300ArTarget : MonoBehaviour, IGTM300Gazeable
    {
        [Header("Color")]
        public Color baseColor      = new Color(0f, 0.85f, 1f);
        public Color hoverColor     = Color.white;
        public Color activatedColor = new Color(1f, 0.35f, 0.1f);

        [Header("Idle Motion")]
        public float spinSpeed     = 25f;
        public float bobAmplitude  = 0.06f;
        public float bobSpeed      = 0.8f;

        [Header("Hover")]
        public float hoverScale    = 1.25f;
        public float scaleLerp     = 8f;

        public bool IsActivated { get; private set; }
        public bool IsHovered   { get; private set; }

        private Renderer rend;
        private MaterialPropertyBlock mpb;
        private Vector3 homePosition;
        private Vector3 homeScale;
        private float bobPhase;
        private float currentSpin;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            rend = GetComponent<Renderer>();
            mpb  = new MaterialPropertyBlock();

            homePosition = transform.localPosition;
            homeScale    = transform.localScale;
            bobPhase     = Random.Range(0f, Mathf.PI * 2f);
            currentSpin  = spinSpeed;

            ApplyColor(baseColor);
        }

        private void Update()
        {
            // 부유
            float bob = Mathf.Sin(Time.time * bobSpeed + bobPhase) * bobAmplitude;
            transform.localPosition = homePosition + Vector3.up * bob;

            // 회전
            float targetSpin = IsActivated ? spinSpeed * 3f : spinSpeed;
            currentSpin = Mathf.Lerp(currentSpin, targetSpin, Time.deltaTime * 4f);
            transform.Rotate(Vector3.up, currentSpin * Time.deltaTime, Space.Self);

            // 크기
            Vector3 target = IsHovered ? homeScale * hoverScale : homeScale;
            transform.localScale = Vector3.Lerp(transform.localScale, target, Time.deltaTime * scaleLerp);
        }

        /// <summary>시선이 올라왔는지 여부. dwell01 은 응시 진행도(0~1)입니다.</summary>
        public void SetHover(bool hovered, float dwell01)
        {
            IsHovered = hovered;

            if (IsActivated)
            {
                ApplyColor(hovered
                    ? Color.Lerp(activatedColor, hoverColor, 0.4f)
                    : activatedColor);
                return;
            }

            ApplyColor(hovered
                ? Color.Lerp(baseColor, hoverColor, Mathf.Clamp01(dwell01))
                : baseColor);
        }

        /// <summary>응시 완료. 활성/비활성을 토글합니다.</summary>
        public void Activate()
        {
            IsActivated = !IsActivated;
            ApplyColor(IsActivated ? activatedColor : baseColor);
            Debug.Log($"[GTM300-AR] '{name}' {(IsActivated ? "활성화" : "비활성화")}");
        }

        // ---- IGTM300Gazeable ----
        public void OnGazeEnter()                 => SetHover(true, 0f);
        public void OnGazeStay(float progress01)  => SetHover(true, progress01);
        public void OnGazeExit()                  => SetHover(false, 0f);
        public void OnGazeSelect()                => Activate();

        private void ApplyColor(Color c)
        {
            if (rend == null) return;
            rend.GetPropertyBlock(mpb);
            mpb.SetColor(ColorId, c);
            rend.SetPropertyBlock(mpb);
        }
    }
}
