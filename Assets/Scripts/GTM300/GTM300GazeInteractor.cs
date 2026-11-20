// -----------------------------------------------------------------------------
//  GTM300GazeInteractor.cs
//  시선(머리 방향) 조준 + 응시 선택(dwell select).
//
//  글래스에는 마우스가 없으므로 시야 중앙에서 레이를 쏴 조준하고,
//  일정 시간 바라보면 선택됩니다. 머리 추적만으로 동작합니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    /// <summary>시선으로 조준 가능한 대상이 구현하는 인터페이스입니다.</summary>
    public interface IGTM300Gazeable
    {
        void OnGazeEnter();
        void OnGazeStay(float progress01);
        void OnGazeExit();
        void OnGazeSelect();
    }

    public class GTM300GazeInteractor : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("시선 기준 카메라. 비우면 Camera.main 을 씁니다.")]
        public Camera gazeCamera;
        [Tooltip("조준점. 카메라의 자식으로 두세요.")]
        public Transform reticle;

        [Header("Gaze")]
        public float maxDistance = 20f;
        [Tooltip("몇 초 응시하면 선택되는지")]
        public float dwellTime = 1.0f;
        [Tooltip("선택 후 재선택까지의 대기 시간")]
        public float reselectDelay = 0.6f;

        [Header("Reticle")]
        public float reticleBaseScale  = 0.010f;
        public float reticleHoverScale = 0.026f;

        private IGTM300Gazeable current;
        private float dwell;
        private float cooldown;

        private Renderer reticleRenderer;
        private MaterialPropertyBlock mpb;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Start()
        {
            if (gazeCamera == null) gazeCamera = Camera.main;

            if (reticle != null)
            {
                reticleRenderer = reticle.GetComponent<Renderer>();
                mpb = new MaterialPropertyBlock();
            }

            if (gazeCamera == null)
                Debug.LogError("[GTM300-AR] 시선 기준 카메라를 찾지 못했습니다.");
        }

        private void Update()
        {
            if (gazeCamera == null) return;

            if (cooldown > 0f) cooldown -= Time.deltaTime;

            IGTM300Gazeable hit = null;
            if (Physics.Raycast(gazeCamera.transform.position,
                                gazeCamera.transform.forward,
                                out RaycastHit info, maxDistance))
            {
                hit = info.collider.GetComponentInParent<MonoBehaviour>() as IGTM300Gazeable
                      ?? FindGazeable(info.collider.transform);
            }

            if (!ReferenceEquals(hit, current))
            {
                current?.OnGazeExit();
                current = hit;
                dwell = 0f;
                current?.OnGazeEnter();
            }

            if (current != null)
            {
                dwell += Time.deltaTime;
                float p = Mathf.Clamp01(dwell / Mathf.Max(0.01f, dwellTime));
                current.OnGazeStay(p);

                if (dwell >= dwellTime && cooldown <= 0f)
                {
                    current.OnGazeSelect();
                    dwell = 0f;
                    cooldown = reselectDelay;
                }

                UpdateReticle(p, true);
            }
            else
            {
                UpdateReticle(0f, false);
            }
        }

        private static IGTM300Gazeable FindGazeable(Transform t)
        {
            while (t != null)
            {
                foreach (var b in t.GetComponents<MonoBehaviour>())
                {
                    if (b is IGTM300Gazeable g) return g;
                }
                t = t.parent;
            }
            return null;
        }

        private void UpdateReticle(float progress01, bool hovering)
        {
            if (reticle == null) return;

            reticle.localScale = Vector3.one *
                Mathf.Lerp(reticleBaseScale, reticleHoverScale, progress01);

            if (reticleRenderer == null) return;

            Color c = hovering
                ? Color.Lerp(new Color(0.6f, 1f, 1f), new Color(1f, 0.55f, 0.1f), progress01)
                : new Color(0.6f, 1f, 1f);

            reticleRenderer.GetPropertyBlock(mpb);
            mpb.SetColor(ColorId, c);
            reticleRenderer.SetPropertyBlock(mpb);
        }
    }
}
