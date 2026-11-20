// -----------------------------------------------------------------------------
//  GTM300ImuReader.cs
//  스마트글래스(GTM300) 온디바이스 IMU 리더
//
//  [중요 — SDK 빌드별 API 차이]
//  개발가이드 v0.3(24.08.23)은 아래 두 메서드를 안내합니다.
//      PanaceaDevice.GetInstance().GetEulerAngles()  → "Pitch,Roll,Yaw,timestamp;"
//      PanaceaDevice.GetInstance().GetQuaternion()   → "z,y,x,w,timestamp;"
//  그러나 GTM300_MAXSTARSDK_Unity_6.2.1_240717 빌드에는 두 메서드가 없고
//      PanaceaDevice.GetInstance().GetIMUDataAsString()
//  만 존재합니다. (Panacea.dll 심볼 확인 결과 GetIMUData 계열만 노출)
//
//  → 이 스크립트는 세 메서드를 순서대로 탐색해 있는 것을 사용합니다.
//    나중에 SDK 를 v0.3 대응 빌드로 교체해도 코드 수정 없이 그대로 동작합니다.
//
//  SDK 타입을 직접 참조하지 않고 리플렉션으로 호출하므로 SDK 임포트 전에도
//  컴파일 에러가 나지 않습니다.
// -----------------------------------------------------------------------------
using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300ImuReader : MonoBehaviour
    {
        public enum SourceApi { None, EulerAngles, Quaternion, ImuDataString }

        [Header("Output")]
        [Tooltip("읽은 자세를 이 Transform 에 적용합니다. 비우면 적용하지 않습니다.")]
        public Transform targetTransform;
        [Tooltip("첫 샘플의 Yaw 를 0 으로 보정합니다. (전원 인가 시 정면 Yaw 가 270 으로 나오는 특성 대응)")]
        public bool zeroYawOnFirstSample = true;
        public bool logToConsole = false;

        public static float Pitch { get; private set; }
        public static float Roll  { get; private set; }
        public static float Yaw   { get; private set; }
        public static Quaternion Rotation { get; private set; } = Quaternion.identity;
        public static long Timestamp { get; private set; }

        /// <summary>실제로 사용 중인 SDK API. 인스펙터/로그 확인용.</summary>
        public static SourceApi ActiveApi { get; private set; } = SourceApi.None;

        public event Action<float, float, float> OnEuler;

        private object _device;
        private MethodInfo _method;
        private bool _resolved;

        private float _yawOffset;
        private bool  _yawOffsetDone;

        // ---------------------------------------------------------------------
        private void Start() => Resolve();

        private void Resolve()
        {
            _resolved = true;

            Type deviceType = FindType("PanaceaDevice");
            if (deviceType == null)
            {
                Debug.LogWarning("[GTM300] PanaceaDevice 타입을 찾지 못했습니다. SDK 임포트 여부를 확인하세요.");
                return;
            }

            var getInstance = deviceType.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.Static);
            _device = getInstance?.Invoke(null, null);
            if (_device == null)
            {
                Debug.LogWarning("[GTM300] PanaceaDevice.GetInstance() 호출에 실패했습니다.");
                return;
            }

            // 가이드 v0.3 API 우선 → 없으면 240717 빌드 API 로 폴백
            const BindingFlags F = BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy;

            if ((_method = deviceType.GetMethod("GetEulerAngles", F)) != null)
            {
                ActiveApi = SourceApi.EulerAngles;
            }
            else if ((_method = deviceType.GetMethod("GetQuaternion", F)
                              ?? deviceType.GetMethod("GetQuiaternion", F)) != null)
            {
                ActiveApi = SourceApi.Quaternion;
            }
            else if ((_method = deviceType.GetMethod("GetIMUDataAsString", F)) != null)
            {
                ActiveApi = SourceApi.ImuDataString;
            }
            else
            {
                ActiveApi = SourceApi.None;
                Debug.LogWarning("[GTM300] PanaceaDevice 에서 IMU 메서드를 찾지 못했습니다.");
                return;
            }

            Debug.Log($"[GTM300] IMU 소스: {ActiveApi} ({_method.Name})");
        }

        private static Type FindType(string typeName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    foreach (var t in asm.GetTypes())
                    {
                        if (t.Name == typeName) return t;
                    }
                }
                catch { /* 일부 어셈블리는 리플렉션 불가 */ }
            }
            return null;
        }

        // ---------------------------------------------------------------------
        private void Update()
        {
            if (!_resolved) Resolve();
            if (_device == null || _method == null) return;

            string raw;
            try { raw = _method.Invoke(_device, null) as string; }
            catch (Exception e) { Debug.LogWarning($"[GTM300] IMU 호출 실패: {e.Message}"); return; }

            if (string.IsNullOrEmpty(raw)) return;

            switch (ActiveApi)
            {
                case SourceApi.EulerAngles:   ParseEuler(raw);     break;
                case SourceApi.Quaternion:    ParseQuaternion(raw); break;
                case SourceApi.ImuDataString: ParseImuString(raw);  break;
            }
        }

        // "Pitch,Roll,Yaw,timestamp;"
        private void ParseEuler(string raw)
        {
            var v = ParseCsv(raw, 3);
            if (v == null) return;
            Commit(v[0], v[1], v[2], v.Length > 3 ? (long)v[3] : 0L);
        }

        // "z,y,x,w,timestamp;"
        private void ParseQuaternion(string raw)
        {
            var v = ParseCsv(raw, 4);
            if (v == null) return;

            Rotation = new Quaternion(v[2], v[1], v[0], v[3]);  // x, y, z, w
            Timestamp = v.Length > 4 ? (long)v[4] : 0L;

            var e = Rotation.eulerAngles;
            ApplyTransform();
            Pitch = e.x; Yaw = e.y; Roll = e.z;
            if (logToConsole) Debug.Log($"[GTM300][Quat] {Rotation}");
            OnEuler?.Invoke(Pitch, Roll, Yaw);
        }

        // GTM-200 과 동일한 ASCII 프레임: "*Pitch,Roll,Yaw\r\n"
        // 100바이트 고정 버퍼라 뒤에 NUL / 이전 프레임 잔재가 붙을 수 있어 방어적으로 자릅니다.
        private void ParseImuString(string raw)
        {
            int star = raw.LastIndexOf('*');
            if (star < 0) return;

            string body = raw.Substring(star + 1);
            int end = body.IndexOfAny(new[] { '\r', '\n', '\0', '*' });
            if (end >= 0) body = body.Substring(0, end);

            var v = ParseCsv(body, 3);
            if (v == null) return;

            // GTM-200 User Guide 7-1-5 의 V2 매핑
            //   iRoll = fPitch,  iPitch = fRoll * (-1),  iYaw = fYaw
            Commit(-v[1], v[0], v[2], 0L);
        }

        private void Commit(float pitch, float roll, float yaw, long timestamp)
        {
            if (zeroYawOnFirstSample)
            {
                if (!_yawOffsetDone) { _yawOffset = yaw; _yawOffsetDone = true; }
                yaw = Mathf.DeltaAngle(_yawOffset, yaw);
            }

            Pitch = pitch; Roll = roll; Yaw = yaw; Timestamp = timestamp;
            Rotation = Quaternion.Euler(pitch, yaw, roll);

            ApplyTransform();
            if (logToConsole) Debug.Log($"[GTM300][{ActiveApi}] P:{Pitch:F2} R:{Roll:F2} Y:{Yaw:F2}");
            OnEuler?.Invoke(Pitch, Roll, Yaw);
        }

        private void ApplyTransform()
        {
            if (targetTransform != null) targetTransform.localRotation = Rotation;
        }

        /// <summary>현재 Yaw 를 0 기준으로 재설정합니다.</summary>
        public void ResetYawOrigin()
        {
            _yawOffset += Yaw;
            _yawOffsetDone = true;
        }

        private static float[] ParseCsv(string raw, int minCount)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            raw = raw.Trim().TrimEnd(';');

            var parts = raw.Split(',');
            if (parts.Length < minCount) return null;

            var result = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out result[i]))
                {
                    if (i < minCount) return null;   // 필수 필드 파싱 실패
                    result[i] = 0f;
                }
            }
            return result;
        }
    }
}
