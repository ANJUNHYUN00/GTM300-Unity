// -----------------------------------------------------------------------------
//  GTM200SerialReader.cs
//  PANACEA GTM-200 9DOF 모듈 UART 리더 (Windows / Mac PC 환경용)
//
//  [GTM-200 User Guide v1.2 기준]
//   UART : 9600 ~ 921600bps (default 115200), No Parity, 8 Data, 1 Stop, No flow control
//   출력 : "*<Pitch>,<Roll>,<Yaw>\r\n"   ex) *-2.20,-0.21,138.37
//   범위 : Pitch ±180, Roll ±90, Yaw 0~360 (전원 공급 시 정면 Yaw = 270)
//   명령 : '1' 자이로 캘리브레이션 / '2' 가속도 / '3' 지자기
//          'E' 지자기 ON / 'D' 지자기 OFF / 'S' 상태 / 'V' 버전
//
//  ※ Player Settings > Api Compatibility Level 을 .NET Framework 로 설정해야
//    System.IO.Ports 가 컴파일됩니다.
// -----------------------------------------------------------------------------
using System;
using System.IO.Ports;
using System.Threading;
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM200SerialReader : MonoBehaviour
    {
        [Header("Serial Port")]
        [Tooltip("장치관리자에서 확인한 포트 (예: COM5, Mac: /dev/tty.usbserial-xxxx)")]
        public string portName = "COM5";
        public int baudRate = 115200;

        [Header("Options")]
        [Tooltip("첫 수신 Yaw 값을 0 으로 보정합니다.")]
        public bool zeroYawOnFirstSample = true;
        [Tooltip("읽은 자세를 이 Transform 에 적용합니다. 비우면 적용하지 않습니다.")]
        public Transform targetTransform;

        // 최신 센서 값
        public static float Pitch { get; private set; }
        public static float Roll  { get; private set; }
        public static float Yaw   { get; private set; }
        public static bool  IsConnected { get; private set; }

        /// <summary>새 샘플 수신 시 호출됩니다. (pitch, roll, yaw)</summary>
        public event Action<float, float, float> OnSample;

        private SerialPort _port;
        private Thread _readThread;
        private volatile bool _running;

        private float _yawCompensation;
        private bool  _yawCompensationDone;

        private readonly object _lock = new object();
        private float _pendingPitch, _pendingRoll, _pendingYaw;
        private volatile bool _hasPending;

        // ---------------------------------------------------------------------
        private void Start() => Open();

        public void Open()
        {
            if (_running) return;
            try
            {
                _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
                {
                    Handshake    = Handshake.None,
                    ReadTimeout  = 200,
                    WriteTimeout = 200,
                    NewLine      = "\r\n",
                    DtrEnable    = true,
                    RtsEnable    = true,
                };
                _port.Open();

                _running = true;
                IsConnected = true;
                _readThread = new Thread(ReadLoop) { IsBackground = true };
                _readThread.Start();

                Debug.Log($"[GTM-200] {portName} @ {baudRate}bps 연결됨.");
            }
            catch (Exception e)
            {
                IsConnected = false;
                Debug.LogError($"[GTM-200] {portName} 열기 실패: {e.Message}");
            }
        }

        public void Close()
        {
            _running = false;
            IsConnected = false;
            try { _readThread?.Join(300); } catch { /* ignore */ }
            try { if (_port != null && _port.IsOpen) _port.Close(); } catch { /* ignore */ }
            _port = null;
        }

        private void OnApplicationPause(bool pause) { if (pause) Close(); }
        private void OnDestroy() => Close();

        // ---------------------------------------------------------------------
        private void ReadLoop()
        {
            while (_running)
            {
                try
                {
                    string line = _port.ReadLine();
                    if (string.IsNullOrEmpty(line)) continue;
                    ParseLine(line);
                }
                catch (TimeoutException) { /* 정상 */ }
                catch (Exception e)
                {
                    if (_running) Debug.LogWarning($"[GTM-200] 읽기 오류: {e.Message}");
                    Thread.Sleep(50);
                }
            }
        }

        // "*-2.20,-0.21,138.37"  →  Pitch, Roll, Yaw
        private void ParseLine(string raw)
        {
            int star = raw.IndexOf('*');
            if (star < 0) return;                       // 데이터 라인이 아님 (Ver, mag 등)
            string body = raw.Substring(star + 1).Trim();

            var parts = body.Split(',');
            if (parts.Length < 3) return;

            if (!float.TryParse(parts[0], out float fPitch)) return;
            if (!float.TryParse(parts[1], out float fRoll))  return;
            if (!float.TryParse(parts[2], out float fYaw))   return;

            // GTM-200 User Guide 7-1. "GTM-200 센서 계산" (V2 매핑)
            //   iRoll  = fPitch
            //   iPitch = fRoll * (-1)
            //   iYaw   = fYaw
            float roll  = fPitch;
            float pitch = -fRoll;
            float yaw   = fYaw;

            if (zeroYawOnFirstSample && !_yawCompensationDone)
            {
                _yawCompensation = yaw;
                _yawCompensationDone = true;
            }
            if (zeroYawOnFirstSample)
            {
                yaw = Mathf.DeltaAngle(_yawCompensation, yaw);
            }

            lock (_lock)
            {
                _pendingPitch = pitch;
                _pendingRoll  = roll;
                _pendingYaw   = yaw;
                _hasPending   = true;
            }
        }

        // 메인 스레드에서 값 반영 (Unity API 는 스레드 안전하지 않음)
        private void Update()
        {
            if (!_hasPending) return;

            float p, r, y;
            lock (_lock)
            {
                p = _pendingPitch; r = _pendingRoll; y = _pendingYaw;
                _hasPending = false;
            }

            Pitch = p; Roll = r; Yaw = y;

            if (targetTransform != null)
                targetTransform.localRotation = Quaternion.Euler(p, y, r);

            OnSample?.Invoke(p, r, y);
        }

        // ---------------------------------------------------------------------
        //  COMMAND (GTM-200 User Guide 6-1)
        // ---------------------------------------------------------------------
        public void SendCommand(char cmd)
        {
            try
            {
                if (_port != null && _port.IsOpen) _port.Write(cmd.ToString());
                else Debug.LogWarning("[GTM-200] 포트가 열려 있지 않습니다.");
            }
            catch (Exception e) { Debug.LogError($"[GTM-200] 명령 전송 실패: {e.Message}"); }
        }

        /// <summary>자이로 캘리브레이션 ('1') — 3초 이상 정지 상태 유지</summary>
        public void CalibrateGyro()          => SendCommand('1');
        /// <summary>가속도 캘리브레이션 ('2') — 평평한 면에 바르게 놓고 3초 대기</summary>
        public void CalibrateAccelerometer() => SendCommand('2');
        /// <summary>지자기 캘리브레이션 ('3') — 45° 이상 기울여 8자로 5초 이상</summary>
        public void CalibrateMagnetometer()  => SendCommand('3');
        /// <summary>지자기 센서 활성화 ('E')</summary>
        public void EnableMagnetometer()     => SendCommand('E');
        /// <summary>지자기 센서 비활성화 ('D')</summary>
        public void DisableMagnetometer()    => SendCommand('D');
        /// <summary>상태 확인 ('S')</summary>
        public void RequestStatus()          => SendCommand('S');
        /// <summary>펌웨어 버전 확인 ('V')</summary>
        public void RequestVersion()         => SendCommand('V');

        /// <summary>현재 Yaw 를 0 기준으로 재설정</summary>
        public void ResetYawOrigin()
        {
            _yawCompensation = Yaw + _yawCompensation;
            _yawCompensationDone = true;
        }
    }
}
