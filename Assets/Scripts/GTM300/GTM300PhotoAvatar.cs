// -----------------------------------------------------------------------------
//  GTM300PhotoAvatar.cs
//  사진 한 장을 아바타로 띄웁니다. 시야에 고정(head-locked)되어 있고,
//  켜지는 순간 부드럽게 나타난 뒤 아주 천천히 위아래로 움직입니다.
//
//  배경이 제거된 PNG(알파 포함)를 전제로 합니다.
//  Optical See-Through 에서는 검은색이 투명하므로, 배경이 투명한 이미지여야
//  사각형 판이 아니라 사람만 떠 있는 것처럼 보입니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300PhotoAvatar : MonoBehaviour
    {
        [Header("Idle Motion")]
        [Tooltip("위아래로 떠다니는 폭(미터). 0 이면 고정됩니다.")]
        public float bobAmplitude = 0.008f;
        public float bobSpeed     = 1.1f;

        [Header("Appear")]
        [Tooltip("켜질 때 서서히 나타나는 시간(초). 0 이면 즉시 표시됩니다.")]
        public float fadeInSeconds = 0.6f;

        private CanvasGroup group;
        private Vector3 homePosition;
        private float phase;
        private float elapsed;

        private void Awake()
        {
            homePosition = transform.localPosition;
            phase = Random.Range(0f, Mathf.PI * 2f);

            group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = fadeInSeconds > 0f ? 0f : 1f;
        }

        /// <summary>튜너가 위치를 바꿀 때 부유 애니메이션의 기준점을 다시 잡아줍니다.</summary>
        public void SetHome(Vector3 localPosition)
        {
            homePosition = localPosition;
            transform.localPosition = localPosition;
        }

        private void Update()
        {
            if (group != null && group.alpha < 1f && fadeInSeconds > 0f)
            {
                elapsed += Time.deltaTime;
                group.alpha = Mathf.Clamp01(elapsed / fadeInSeconds);
            }

            if (bobAmplitude > 0f)
            {
                float bob = Mathf.Sin(Time.time * bobSpeed + phase) * bobAmplitude;
                transform.localPosition = homePosition + Vector3.up * bob;
            }
        }
    }
}
