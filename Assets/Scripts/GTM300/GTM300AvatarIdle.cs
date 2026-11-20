// -----------------------------------------------------------------------------
//  GTM300AvatarIdle.cs
//  아바타가 가만히 있을 때의 미세한 움직임. 정지 상태보다 훨씬 살아있어 보입니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300AvatarIdle : MonoBehaviour
    {
        public float bobAmplitude = 0.012f;
        public float bobSpeed     = 1.6f;
        public float swayDegrees  = 6f;
        public float swaySpeed    = 0.9f;

        private Vector3 homePosition;
        private float phase;

        private void Awake()
        {
            homePosition = transform.localPosition;
            phase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void Update()
        {
            float t = Time.time;
            transform.localPosition = homePosition +
                Vector3.up * (Mathf.Sin(t * bobSpeed + phase) * bobAmplitude);
            transform.localRotation =
                Quaternion.Euler(0f, Mathf.Sin(t * swaySpeed + phase) * swayDegrees, 0f);
        }
    }
}
