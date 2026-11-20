// -----------------------------------------------------------------------------
//  GTM300Diagnostics.cs
//  "글래스에 아무것도 안 보인다" 를 진단하기 위한 런타임 리포터.
//
//  씬에 추가할 필요가 없습니다. [RuntimeInitializeOnLoadMethod] 로 빌드된 앱이
//  시작될 때 자동으로 붙어서 Player.log 에 상태를 찍습니다.
//
//  확인 포인트
//   1) Display.displays.Length  → 글래스가 2번째 디스플레이로 잡혔는가
//   2) 각 Camera 의 targetDisplay → OST 좌/우 눈 카메라가 Display 1 로 갔는가
//   3) ImageTrackable 의 Renderer.enabled → 지금 트래킹에 성공한 상태인가
//
//  진단이 끝나면 이 파일은 지워도 됩니다.
// -----------------------------------------------------------------------------
using System.Collections;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300Diagnostics : MonoBehaviour
    {
        private const float IntervalSeconds = 2f;
        private const int   MaxReports      = 10;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoAttach()
        {
            var go = new GameObject("~GTM300Diagnostics");
            go.AddComponent<GTM300Diagnostics>();
            DontDestroyOnLoad(go);
        }

        private void Start()
        {
            ReportDisplays();
            ReportCameras();
            StartCoroutine(ReportLoop());
        }

        /// <summary>
        /// 어떤 카메라 장치들이 있고, SDK 가 몇 번을 집는지 확인합니다.
        /// 빌드된 Windows 앱은 Configuration.CameraType 값을 장치 인덱스로 사용합니다.
        /// (CameraDevice.cs: 에디터가 아니면 WebcamType 이 아니라 CameraType 을 씀)
        /// </summary>
        private void ReportCameras()
        {
            var sb = new StringBuilder();
            sb.AppendLine("===== [GTM300-DIAG] CAMERA DEVICES =====");

            var devices = WebCamTexture.devices;
            sb.AppendLine($"연결된 카메라 장치: {devices.Length} 개");
            for (int i = 0; i < devices.Length; i++)
            {
                sb.AppendLine($"  [{i}] \"{devices[i].name}\"  front={devices[i].isFrontFacing}");
            }

            // Configuration 값을 리플렉션으로 읽습니다 (SDK 타입 직접 참조 회피)
            try
            {
                var cfgType = System.AppDomain.CurrentDomain.GetAssemblies()
                    .SelectMany(a => { try { return a.GetTypes(); } catch { return new System.Type[0]; } })
                    .FirstOrDefault(t => t.Name == "AbstractConfigurationScriptableObject");

                if (cfgType != null)
                {
                    var get = cfgType.GetMethod("GetInstance",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    var cfg = get?.Invoke(null, null);
                    if (cfg != null)
                    {
                        foreach (var fn in new[] { "CameraType", "WebcamType", "CameraResolution", "WearableType" })
                        {
                            var f = cfgType.GetField(fn);
                            if (f != null)
                                sb.AppendLine($"Configuration.{fn,-18} = {f.GetValue(cfg)}  (int {System.Convert.ToInt32(f.GetValue(cfg))})");
                        }
                    }
                }
            }
            catch (System.Exception e) { sb.AppendLine($"Configuration 읽기 실패: {e.Message}"); }

            sb.AppendLine(">>> 빌드된 앱은 Configuration.CameraType 을 장치 인덱스로 사용합니다.");
            sb.AppendLine(">>> 위 목록에서 글래스 카메라가 [0] 이 아니라면 그게 원인입니다.");

            Debug.Log(sb.ToString());
        }

        private void ReportDisplays()
        {
            var sb = new StringBuilder();
            sb.AppendLine("===== [GTM300-DIAG] DISPLAY =====");
            sb.AppendLine($"isEditor            : {Application.isEditor}");
            sb.AppendLine($"Display.displays    : {Display.displays.Length} 개");

            for (int i = 0; i < Display.displays.Length; i++)
            {
                var d = Display.displays[i];
                sb.AppendLine($"  [{i}] active={d.active}  " +
                              $"system={d.systemWidth}x{d.systemHeight}  " +
                              $"rendering={d.renderingWidth}x{d.renderingHeight}");
            }

            sb.AppendLine($"Screen              : {Screen.width}x{Screen.height} " +
                          $"fullScreen={Screen.fullScreen} mode={Screen.fullScreenMode}");
            sb.AppendLine($"currentResolution   : {Screen.currentResolution}");

            if (Display.displays.Length < 2)
            {
                sb.AppendLine(">>> 경고: 디스플레이가 1개뿐입니다. OST 좌/우 눈 카메라는 " +
                              "Display 1(두번째)로 출력되므로 글래스에 아무것도 보이지 않습니다.");
            }

            Debug.Log(sb.ToString());
        }

        private IEnumerator ReportLoop()
        {
            for (int n = 0; n < MaxReports; n++)
            {
                yield return new WaitForSeconds(IntervalSeconds);

                var sb = new StringBuilder();
                sb.AppendLine($"===== [GTM300-DIAG] STATE #{n + 1} =====");

                var cams = Camera.allCameras;
                sb.AppendLine($"활성 카메라 {cams.Length}개");
                foreach (var c in cams)
                {
                    sb.AppendLine($"  {c.name,-22} targetDisplay={c.targetDisplay} " +
                                  $"enabled={c.enabled} depth={c.depth} " +
                                  $"rect=({c.rect.x:F2},{c.rect.y:F2},{c.rect.width:F2},{c.rect.height:F2}) " +
                                  $"clear={c.clearFlags} cull={c.cullingMask}");
                }

                var trackables = FindObjectsOfType<MonoBehaviour>()
                    .Where(b => b != null && b.GetType().Name.EndsWith("TrackableBehaviour"))
                    .ToArray();

                sb.AppendLine($"Trackable {trackables.Length}개");
                foreach (var t in trackables)
                {
                    var rends = t.GetComponentsInChildren<Renderer>(true);
                    int on = rends.Count(r => r.enabled);
                    sb.AppendLine($"  {t.gameObject.name,-18} ({t.GetType().Name})  " +
                                  $"activeInHierarchy={t.gameObject.activeInHierarchy}  " +
                                  $"Renderer {on}/{rends.Length} 켜짐  " +
                                  $"pos={t.transform.position}");

                    foreach (var r in rends)
                    {
                        sb.AppendLine($"      - {r.gameObject.name,-14} enabled={r.enabled} " +
                                      $"visible={r.isVisible} layer={r.gameObject.layer}");
                    }
                }

                // 트래킹 성공 여부를 Renderer 상태로 추정
                bool anyVisible = trackables.Any(t =>
                    t.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled));
                sb.AppendLine(anyVisible
                    ? ">>> 트래킹 성공 상태 (콘텐츠 렌더러가 켜져 있음)"
                    : ">>> 트래킹 실패 상태 (타깃을 못 찾는 중)");

                Debug.Log(sb.ToString());
            }

            Debug.Log("[GTM300-DIAG] 리포트 종료.");
        }
    }
}
