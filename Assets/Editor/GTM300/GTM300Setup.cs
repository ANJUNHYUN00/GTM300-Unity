// -----------------------------------------------------------------------------
//  GTM300Setup.cs
//  Panacea GTM300 AR SDK (MAXST) - Unity 자동 설정 유틸리티
//  "GTM300 AR SDK 개발가이드 v0.3" 의 Setup Guide / License Key / Tutorial 절차를
//  에디터 메뉴 한 번으로 수행합니다.
//
//  * SDK 타입을 직접 참조하지 않고 리플렉션 + SerializedObject 로 접근하므로
//    SDK 패키지를 임포트하기 전/후 어느 시점에도 컴파일 에러가 나지 않습니다.
//
//  메뉴: Unity 상단 "GTM300" 메뉴
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Panacea.GTM300.EditorTools
{
    public static class GTM300Setup
    {
        // ---------------------------------------------------------------------
        // 발급받은 라이선스 정보
        // ---------------------------------------------------------------------
        public const string PackageName = "com.panacea.gtmsdk2";
        public const string LicenseKey  = "AqMkEkknzALn2j0gbzeBQbswhs17KPNce/J6/nmSyTE=";

        private const string SceneFolder = "Assets/Scenes";

        // =====================================================================
        //  0. 전체 실행
        // =====================================================================
        [MenuItem("GTM300/0. 전체 자동 설정 실행 (OST + VST 씬 모두 생성)", false, 0)]
        public static void RunAllBoth()
        {
            ApplyProjectSettings();
            BuildImageTrackerScene(false);              // Video See-Through 씬
            BuildImageTrackerScene(true);               // Optical See-Through 씬 (마지막으로 열림)
            ApplyLicenseAndWearable("OPTICAL_SEE_THROUGH");
            AddScenesToBuildSettings();
            Debug.Log("[GTM300] 전체 자동 설정 완료 — OST/VST 씬이 모두 생성되었습니다. " +
                      "Wearable Type 은 현재 Optical See-Through 입니다. " +
                      "Video See-Through 로 테스트하려면 메뉴 2 에서 None 으로 바꾸세요.");
        }

        [MenuItem("GTM300/0. 전체 자동 설정 실행 (Optical See-Through)", false, 1)]
        public static void RunAllOst()
        {
            ApplyProjectSettings();
            ApplyLicenseAndWearable("OPTICAL_SEE_THROUGH");
            BuildImageTrackerScene(true);
            AddScenesToBuildSettings();
            Debug.Log("[GTM300] 전체 자동 설정 완료 (Optical See-Through).");
        }

        [MenuItem("GTM300/0. 전체 자동 설정 실행 (Video See-Through)", false, 2)]
        public static void RunAllVst()
        {
            ApplyProjectSettings();
            ApplyLicenseAndWearable("NONE");
            BuildImageTrackerScene(false);
            AddScenesToBuildSettings();
            Debug.Log("[GTM300] 전체 자동 설정 완료 (Video See-Through).");
        }

        // =====================================================================
        //  1. Player / Project Settings
        //     - Package Name : com.panacea.gtmsdk2
        //     - Api Compatibility Level : .NET Framework  (SerialPort 컴파일 에러 대응)
        //     - Min SDK : Android 8.0 (API 26)
        // =====================================================================
        [MenuItem("GTM300/1. Player 설정 적용 (패키지명 / .NET Framework)", false, 20)]
        public static void ApplyProjectSettings()
        {
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, PackageName);
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone, PackageName);
            PlayerSettings.companyName = "Panacea";

            SetApiCompatibilityDotNetFramework(BuildTargetGroup.Android);
            SetApiCompatibilityDotNetFramework(BuildTargetGroup.Standalone);

            // Window/Mac 빌드는 SerialPort 사용을 위해 Mono 권장
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);

            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;

            SyncMaxstDefine();

            AssetDatabase.SaveAssets();
            Debug.Log($"[GTM300] Player 설정 적용 완료 (PackageName={PackageName}, Api=.NET Framework, minSdk=26).");
        }

        // ---------------------------------------------------------------------
        //  SDK 임포트 여부를 감지해 MAXST_AR 스크립팅 심볼을 동기화합니다.
        //  (GTM300ImageTrackerController.cs 가 이 심볼로 가드되어 있습니다)
        // ---------------------------------------------------------------------
        [MenuItem("GTM300/1b. MAXST_AR 스크립팅 심볼 동기화", false, 23)]
        public static void SyncMaxstDefine()
        {
            bool sdkPresent = FindTypeByScriptName("TrackerManager") != null
                           || FindPrefab("ARCamera") != null;

            foreach (var group in new[] { BuildTargetGroup.Android, BuildTargetGroup.Standalone })
            {
                string raw = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
                var symbols = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                                 .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

                bool has = symbols.Contains("MAXST_AR");
                if (sdkPresent && !has)       symbols.Add("MAXST_AR");
                else if (!sdkPresent && has)  symbols.Remove("MAXST_AR");
                else                          continue;

                PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", symbols));
            }

            Debug.Log($"[GTM300] MAXST_AR 심볼 {(sdkPresent ? "활성화" : "비활성화")} " +
                      $"(SDK {(sdkPresent ? "감지됨" : "미감지")}).");
        }

        private static void SetApiCompatibilityDotNetFramework(BuildTargetGroup group)
        {
            // Unity 2021+ : NET_Unity_4_8 / Unity 2018~2020 : NET_4_6
            var enumType = typeof(ApiCompatibilityLevel);
            foreach (var name in new[] { "NET_Unity_4_8", "NET_4_6" })
            {
                if (Enum.IsDefined(enumType, name))
                {
                    var value = (ApiCompatibilityLevel)Enum.Parse(enumType, name);
                    PlayerSettings.SetApiCompatibilityLevel(group, value);
                    return;
                }
            }
            Debug.LogWarning("[GTM300] .NET Framework 레벨을 찾지 못했습니다. 수동으로 설정하세요.");
        }

        // =====================================================================
        //  2. Configuration(ScriptableObject) 에 라이선스 키 / Wearable Type 주입
        // =====================================================================
        [MenuItem("GTM300/2. 라이선스 키 주입 + Optical See-Through", false, 21)]
        public static void ApplyLicenseOst() => ApplyLicenseAndWearable("OPTICAL_SEE_THROUGH");

        [MenuItem("GTM300/2. 라이선스 키 주입 + Video See-Through(None)", false, 22)]
        public static void ApplyLicenseVst() => ApplyLicenseAndWearable("NONE");

        public static void ApplyLicenseAndWearable(string wearableHint)
        {
            var config = FindConfigurationAsset();
            if (config == null)
            {
                Debug.LogError("[GTM300] Configuration 애셋을 찾지 못했습니다. " +
                               "Panacea 유니티용 MAXST AR SDK 패키지를 먼저 임포트하세요.");
                return;
            }

            var so = new SerializedObject(config);
            bool licenseSet  = SetStringPropertyContaining(so, "license", LicenseKey);
            bool wearableSet = SetEnumPropertyContaining(so, "wearable", wearableHint);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            Debug.Log($"[GTM300] Configuration({AssetDatabase.GetAssetPath(config)}) " +
                      $"license={(licenseSet ? "OK" : "FAIL")}, wearable[{wearableHint}]={(wearableSet ? "OK" : "FAIL")}");
        }

        private static UnityEngine.Object FindConfigurationAsset()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject Configuration"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var obj  = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (obj != null && obj.GetType().Name.IndexOf("Configuration", StringComparison.OrdinalIgnoreCase) >= 0)
                    return obj;
            }
            return null;
        }

        private static bool SetStringPropertyContaining(SerializedObject so, string nameFragment, string value)
        {
            var it = so.GetIterator();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (it.propertyType == SerializedPropertyType.String &&
                    it.name.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    it.stringValue = value;
                    return true;
                }
            }
            return false;
        }

        private static bool SetEnumPropertyContaining(SerializedObject so, string nameFragment, string enumNameHint)
        {
            var it = so.GetIterator();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (it.propertyType != SerializedPropertyType.Enum) continue;
                if (it.name.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) < 0) continue;

                string normalizedHint = Normalize(enumNameHint);
                for (int i = 0; i < it.enumNames.Length; i++)
                {
                    if (Normalize(it.enumNames[i]) == normalizedHint)
                    {
                        it.enumValueIndex = i;
                        return true;
                    }
                }
                Debug.LogWarning($"[GTM300] '{it.name}' 에서 '{enumNameHint}' 를 찾지 못했습니다. " +
                                 $"가능한 값: {string.Join(", ", it.enumNames)}");
                return false;
            }
            return false;
        }

        private static string Normalize(string s) =>
            new string(s.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        // =====================================================================
        //  3. Image Tracker 씬 자동 구성 (가이드 3.1 절차)
        // =====================================================================
        [MenuItem("GTM300/3. ImageTracker 씬 자동 생성 (Optical See-Through)", false, 40)]
        public static void BuildImageTrackerSceneOst() => BuildImageTrackerScene(true);

        [MenuItem("GTM300/3. ImageTracker 씬 자동 생성 (Video See-Through)", false, 41)]
        public static void BuildImageTrackerSceneVst() => BuildImageTrackerScene(false);

        public static void BuildImageTrackerScene(bool opticalSeeThrough)
        {
            var arCameraPrefab      = FindPrefab("ARCamera");
            var imageTrackablePrefab = FindPrefab("ImageTrackable");
            if (arCameraPrefab == null || imageTrackablePrefab == null)
            {
                Debug.LogError("[GTM300] MaxstAR/Prefabs 의 ARCamera / ImageTrackable 프리팹을 찾지 못했습니다. " +
                               "SDK 패키지 임포트 여부를 확인하세요.");
                return;
            }

            // 새 씬 생성 후 기본 Main Camera 제거
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == "Main Camera") UnityEngine.Object.DestroyImmediate(go);
            }

            var arCamera = (GameObject)PrefabUtility.InstantiatePrefab(arCameraPrefab);
            arCamera.name = "ARCamera";

            var imageTrackable = (GameObject)PrefabUtility.InstantiatePrefab(imageTrackablePrefab);
            imageTrackable.name = "ImageTrackable";

            // 증강될 콘텐츠(Cube) - 가이드 3.1.1 6)
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Cube";
            cube.transform.SetParent(imageTrackable.transform, false);
            cube.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);

            // EventSystem
            if (UnityEngine.Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            // UI Canvas
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler),
                                          typeof(UnityEngine.UI.GraphicRaycaster));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            // TouchController.getFirstSelectableOrNull() 이 Selectable 을 하나도 못 찾으면
            // InvalidOperationException(Sequence contains no elements) 으로 Start() 가 중단됩니다.
            // 최소 1개의 Selectable 을 보장합니다.
            CreatePlaceholderButton(canvasGo.transform, "NormalModeButton", "Normal");

            GameObject canvasTrackable = null;
            if (opticalSeeThrough)
            {
                // 가이드 3.1.2 2) : CanvasTrackable(빈 오브젝트) 하위에 World 모드 캔버스
                canvasTrackable = new GameObject("CanvasTrackable");
                var worldCanvasGo = new GameObject("OpticalCanvas", typeof(Canvas),
                                                   typeof(UnityEngine.UI.CanvasScaler),
                                                   typeof(UnityEngine.UI.GraphicRaycaster));
                worldCanvasGo.transform.SetParent(canvasTrackable.transform, false);
                var worldCanvas = worldCanvasGo.GetComponent<Canvas>();
                worldCanvas.renderMode = RenderMode.WorldSpace;
                var rt = worldCanvasGo.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(400f, 300f);
                rt.localScale = Vector3.one * 0.001f;

                CreatePlaceholderButton(worldCanvasGo.transform, "OpticalButton", "Normal");
            }

            // SceneManager : ImageTrackerSample + TouchController
            var sceneManager = new GameObject("SceneManager");
            var sampleType  = FindTypeByScriptName("ImageTrackerSample");
            var touchType   = FindTypeByScriptName("TouchController");

            Component sample = sampleType != null ? sceneManager.AddComponent(sampleType) : null;
            Component touch  = touchType  != null ? sceneManager.AddComponent(touchType)  : null;

            if (sample != null)
            {
                var sso = new SerializedObject(sample);
                SetObjectPropertyContaining(sso, "arcamera", arCamera.GetComponent<Camera>());
                if (canvasTrackable != null)
                    SetObjectPropertyContaining(sso, "canvastrackable", canvasTrackable);
                sso.ApplyModifiedPropertiesWithoutUndo();
            }
            else Debug.LogWarning("[GTM300] ImageTrackerSample 스크립트를 찾지 못해 컴포넌트를 붙이지 못했습니다.");

            if (touch != null)
            {
                var tso = new SerializedObject(touch);
                SetObjectPropertyContaining(tso, "targetcanvas", canvasGo.GetComponent<Canvas>());
                if (canvasTrackable != null)
                {
                    var worldCanvas = canvasTrackable.GetComponentInChildren<Canvas>();
                    SetObjectPropertyContaining(tso, "opticaltargetcanvas", worldCanvas);
                }
                tso.ApplyModifiedPropertiesWithoutUndo();
            }
            else Debug.LogWarning("[GTM300] TouchController 스크립트를 찾지 못해 컴포넌트를 붙이지 못했습니다.");

            // 타깃 맵(*.2dmap) 자동 연결 — 이게 비어 있으면 트래킹이 절대 성공하지 않습니다.
            AssignSampleTarget(imageTrackable);

            // 저장
            System.IO.Directory.CreateDirectory(SceneFolder);
            string scenePath = $"{SceneFolder}/GTM300_ImageTracker_{(opticalSeeThrough ? "OST" : "VST")}.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.Refresh();

            Debug.Log($"[GTM300] ImageTracker 씬 생성 완료: {scenePath}  " +
                      "(타깃 맵은 자동 연결되었습니다. 드래그할 필요 없이 바로 Build And Run 하세요)");
        }

        // ---------------------------------------------------------------------
        //  Canvas 에 Selectable 하나를 보장 (TouchController 예외 방지)
        // ---------------------------------------------------------------------
        private static GameObject CreatePlaceholderButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image),
                                    typeof(UnityEngine.UI.Button));
            go.transform.SetParent(parent, false);

            go.GetComponent<UnityEngine.UI.Image>().color = new Color(1f, 1f, 1f, 0.35f);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot     = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-20f, -20f);
            rt.sizeDelta = new Vector2(160f, 48f);

            // ※ 글자(Text)는 일부러 만들지 않습니다.
            //   AssetDatabase.GetBuiltinExtraResource<Font>() 는 Unity 버전에 따라
            //   Arial.ttf / LegacyRuntime.ttf 가 모두 없을 수 있고, 실패 시 Console 에
            //   에러를 찍으면서 예외까지 던져 씬 생성이 중단됩니다.
            //   이 버튼의 목적은 TouchController 가 Selectable 을 1개라도 찾게 하는 것뿐이라
            //   라벨은 필요 없습니다.

            return go;
        }

        // ---------------------------------------------------------------------
        //  ImageTrackable 에 샘플 타깃(*.2dmap) 연결
        //  공식 ImageTrackableEditor 의 드래그&드롭 동작을 그대로 재현합니다:
        //    TrackerDataFileName 프로퍼티에 "StreamingAssets 기준 상대경로" 를 넣으면
        //    OnTrackerDataFileChanged() 가 TrackableName / 타깃 크기 / 프리뷰를 채웁니다.
        // ---------------------------------------------------------------------
        [MenuItem("GTM300/3c. 열린 씬의 ImageTrackable 에 샘플 타깃 연결", false, 42)]
        public static void AssignSampleTargetToOpenScene()
        {
            var behaviours = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>()
                .Where(b => b != null && b.GetType().Name == "ImageTrackableBehaviour")
                .ToArray();

            if (behaviours.Length == 0)
            {
                Debug.LogError("[GTM300] 열린 씬에서 ImageTrackable 을 찾지 못했습니다.");
                return;
            }

            int ok = 0;
            foreach (var b in behaviours)
            {
                if (AssignSampleTarget(b.gameObject)) ok++;
            }

            if (ok > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes();
                Debug.Log($"[GTM300] {ok}개 ImageTrackable 에 타깃을 연결하고 씬을 저장했습니다.");
            }
        }

        private static bool AssignSampleTarget(GameObject imageTrackable)
        {
            if (imageTrackable == null) return false;

            Component beh = imageTrackable.GetComponents<Component>()
                .FirstOrDefault(c => c != null && c.GetType().Name == "ImageTrackableBehaviour");
            if (beh == null)
            {
                Debug.LogWarning("[GTM300] ImageTrackableBehaviour 컴포넌트를 찾지 못했습니다.");
                return false;
            }

            string assetPath = FindSampleTargetMap();
            if (assetPath == null)
            {
                Debug.LogWarning("[GTM300] Assets/StreamingAssets 아래에서 *.2dmap 을 찾지 못했습니다.");
                return false;
            }

            var dataObject = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
            string relative = assetPath.Replace("Assets/StreamingAssets/", "");

            var type = beh.GetType();
            var objProp  = type.GetProperty("TrackerDataFileObject");
            var nameProp = type.GetProperty("TrackerDataFileName");

            if (nameProp == null)
            {
                Debug.LogWarning("[GTM300] TrackerDataFileName 프로퍼티를 찾지 못했습니다.");
                return false;
            }

            try
            {
                if (objProp != null) objProp.SetValue(beh, dataObject, null);
                // 이 setter 가 OnTrackerDataFileChanged() 를 호출해 TrackableName 등을 채웁니다.
                nameProp.SetValue(beh, relative, null);
            }
            catch (Exception e)
            {
                Debug.LogError($"[GTM300] 타깃 연결 실패: {e.Message}");
                return false;
            }

            EditorUtility.SetDirty(beh);

            var tnProp = type.GetProperty("TrackableName");
            string trackableName = tnProp != null ? tnProp.GetValue(beh, null) as string : "?";
            Debug.Log($"[GTM300] 타깃 연결 완료: {relative}  (TrackableName = {trackableName})");
            return true;
        }

        private static string FindSampleTargetMap()
        {
            var maps = AssetDatabase.FindAssets("t:Object", new[] { "Assets/StreamingAssets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".2dmap", StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .OrderBy(p => p)
                .ToList();

            if (maps.Count == 0) return null;

            // maxst_cup 을 우선 사용 (가이드 샘플 PDF 에 포함된 타깃)
            return maps.FirstOrDefault(p => p.IndexOf("cup", StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? maps[0];
        }

        private static bool SetObjectPropertyContaining(SerializedObject so, string nameFragment, UnityEngine.Object value)
        {
            var it = so.GetIterator();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (it.propertyType == SerializedPropertyType.ObjectReference &&
                    Normalize(it.name).Contains(Normalize(nameFragment)))
                {
                    it.objectReferenceValue = value;
                    return true;
                }
            }
            return false;
        }

        private static GameObject FindPrefab(string prefabName)
        {
            foreach (var guid in AssetDatabase.FindAssets($"{prefabName} t:Prefab"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == prefabName)
                    return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            return null;
        }

        private static Type FindTypeByScriptName(string scriptName)
        {
            foreach (var guid in AssetDatabase.FindAssets($"{scriptName} t:MonoScript"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != scriptName) continue;
                var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                var t = ms != null ? ms.GetClass() : null;
                if (t != null) return t;
            }
            return null;
        }

        // =====================================================================
        //  4. Build Settings 에 씬 등록
        // =====================================================================
        [MenuItem("GTM300/4. Build Settings 에 씬 등록", false, 60)]
        public static void AddScenesToBuildSettings()
        {
            var paths = new List<string>();

            // 샘플 씬 우선
            foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.Contains("MaxstARSamples/Scenes") || p.StartsWith(SceneFolder))
                    paths.Add(p);
            }

            if (paths.Count == 0)
            {
                Debug.LogWarning("[GTM300] 등록할 씬을 찾지 못했습니다.");
                return;
            }

            EditorBuildSettings.scenes = paths.Distinct()
                .Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
            Debug.Log($"[GTM300] Build Settings 에 {paths.Distinct().Count()}개 씬 등록 완료.");
        }

        // =====================================================================
        //  5. IMU 전용 테스트 씬 (카메라 불필요)
        // =====================================================================
        [MenuItem("GTM300/5. IMU 테스트 씬 생성 (카메라 불필요)", false, 70)]
        public static void BuildImuTestScene()
        {
            var arCameraPrefab = FindPrefab("ARCamera");
            if (arCameraPrefab == null)
            {
                Debug.LogError("[GTM300] ARCamera 프리팹을 찾지 못했습니다. SDK 임포트를 확인하세요.");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == "Main Camera") UnityEngine.Object.DestroyImmediate(go);
            }

            var arCamera = (GameObject)PrefabUtility.InstantiatePrefab(arCameraPrefab);
            arCamera.name = "ARCamera";
            arCamera.transform.position = Vector3.zero;
            arCamera.transform.rotation = Quaternion.identity;

            // 사방에 색이 다른 큐브를 배치합니다.
            // 머리를 돌렸을 때 어느 방향을 보고 있는지 바로 알 수 있습니다.
            var world = new GameObject("World");
            var layout = new (string name, Vector3 pos, Color color)[]
            {
                ("Front_Red",     new Vector3( 0f,  0f,  2f), Color.red),
                ("Back_Cyan",     new Vector3( 0f,  0f, -2f), Color.cyan),
                ("Left_Green",    new Vector3(-2f,  0f,  0f), Color.green),
                ("Right_Yellow",  new Vector3( 2f,  0f,  0f), Color.yellow),
                ("Up_Blue",       new Vector3( 0f,  2f,  0f), Color.blue),
                ("Down_Magenta",  new Vector3( 0f, -2f,  0f), Color.magenta),
            };

            System.IO.Directory.CreateDirectory("Assets/GTM300/Materials");

            foreach (var item in layout)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = item.name;
                cube.transform.SetParent(world.transform, false);
                cube.transform.localPosition = item.pos;
                cube.transform.localScale = Vector3.one * 0.4f;

                string matPath = $"Assets/GTM300/Materials/{item.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Standard")) { color = item.color };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.color = item.color;
                    EditorUtility.SetDirty(mat);
                }

                cube.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }

            // 정면 기준을 알 수 있도록 바닥에 큰 판을 하나 둡니다.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.SetParent(world.transform, false);
            floor.transform.localPosition = new Vector3(0f, -1.2f, 0f);
            floor.transform.localScale = Vector3.one * 0.6f;

            // 컨트롤러
            var controllerGo = new GameObject("IMUController");
            var readerType     = FindTypeByScriptName("GTM300ImuReader");
            var controllerType = FindTypeByScriptName("GTM300ImuSceneController");

            if (readerType == null || controllerType == null)
            {
                Debug.LogError("[GTM300] GTM300ImuReader / GTM300ImuSceneController 스크립트를 찾지 못했습니다. " +
                               "컴파일이 끝났는지 확인하세요.");
                return;
            }

            controllerGo.AddComponent(readerType);
            var controller = controllerGo.AddComponent(controllerType);

            var cso = new SerializedObject(controller);
            SetObjectPropertyContaining(cso, "camerarig", arCamera.transform);
            SetObjectPropertyContaining(cso, "targetobject", world.transform);
            cso.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory(SceneFolder);
            string scenePath = $"{SceneFolder}/GTM300_ImuTest.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Build Settings 0번으로 올립니다.
            var others = EditorBuildSettings.scenes.Where(x => x.path != scenePath).ToList();
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(scenePath, true) };
            list.AddRange(others);
            EditorBuildSettings.scenes = list.ToArray();

            Debug.Log($"[GTM300] IMU 테스트 씬 생성 완료: {scenePath}  " +
                      "Build Settings 0번에 등록했습니다. 바로 Build And Run 하세요. " +
                      "(카메라를 전혀 사용하지 않습니다)");
        }

        // =====================================================================
        //  6. AR 데모 씬 (카메라 불필요 / 시선 인터랙션)
        // =====================================================================
        [MenuItem("GTM300/6. AR 데모 씬 생성 (시선 인터랙션)", false, 71)]
        public static void BuildArDemoScene()
        {
            var arCameraPrefab = FindPrefab("ARCamera");
            if (arCameraPrefab == null)
            {
                Debug.LogError("[GTM300] ARCamera 프리팹을 찾지 못했습니다.");
                return;
            }

            var readerType     = FindTypeByScriptName("GTM300ImuReader");
            var rigType        = FindTypeByScriptName("GTM300ImuSceneController");
            var gazeType       = FindTypeByScriptName("GTM300GazeInteractor");
            var targetType     = FindTypeByScriptName("GTM300ArTarget");

            if (readerType == null || rigType == null || gazeType == null || targetType == null)
            {
                Debug.LogError("[GTM300] GTM300 스크립트를 찾지 못했습니다. 컴파일이 끝났는지 확인하세요. " +
                               $"(reader={readerType != null}, rig={rigType != null}, " +
                               $"gaze={gazeType != null}, target={targetType != null})");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == "Main Camera" || go.name == "Directional Light")
                    UnityEngine.Object.DestroyImmediate(go);
            }

            var hologramMat = GetOrCreateUnlitMaterial("Hologram", new Color(0f, 0.85f, 1f));
            var gridMat     = GetOrCreateUnlitMaterial("GridLine", new Color(0f, 0.30f, 0.45f));
            var reticleMat  = GetOrCreateUnlitMaterial("Reticle",  new Color(0.6f, 1f, 1f));

            // ----- ARCamera -----
            var arCamera = (GameObject)PrefabUtility.InstantiatePrefab(arCameraPrefab);
            arCamera.name = "ARCamera";
            arCamera.transform.position = Vector3.zero;
            arCamera.transform.rotation = Quaternion.identity;

            var cam = arCamera.GetComponent<Camera>();
            if (cam != null)
            {
                // Optical See-Through 에서는 검은색이 투명하게 보입니다.
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.nearClipPlane = 0.05f;
            }

            // ----- 레티클 (시야 중앙 고정) -----
            var reticle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            reticle.name = "Reticle";
            reticle.transform.SetParent(arCamera.transform, false);
            reticle.transform.localPosition = new Vector3(0f, 0f, 1.5f);
            reticle.transform.localScale = Vector3.one * 0.012f;
            reticle.GetComponent<MeshRenderer>().sharedMaterial = reticleMat;
            UnityEngine.Object.DestroyImmediate(reticle.GetComponent<Collider>());  // 시선을 막으면 안 됩니다

            // ----- 공간에 고정된 홀로그램들 -----
            var world = new GameObject("World");

            var shapes = new (PrimitiveType shape, string name, Color color, float yaw, float height)[]
            {
                (PrimitiveType.Cube,     "Node_Front",  new Color(0.00f, 0.85f, 1.00f),   0f,  0.0f),
                (PrimitiveType.Sphere,   "Node_Right",  new Color(0.30f, 1.00f, 0.55f),  60f,  0.35f),
                (PrimitiveType.Capsule,  "Node_BackR",  new Color(1.00f, 0.85f, 0.20f), 120f, -0.25f),
                (PrimitiveType.Cube,     "Node_Back",   new Color(1.00f, 0.45f, 0.75f), 180f,  0.15f),
                (PrimitiveType.Cylinder, "Node_BackL",  new Color(0.65f, 0.55f, 1.00f), 240f, -0.30f),
                (PrimitiveType.Sphere,   "Node_Left",   new Color(1.00f, 0.60f, 0.30f), 300f,  0.30f),
            };

            const float radius = 2.5f;
            foreach (var item in shapes)
            {
                var go = GameObject.CreatePrimitive(item.shape);
                go.name = item.name;
                go.transform.SetParent(world.transform, false);

                float rad = item.yaw * Mathf.Deg2Rad;
                go.transform.localPosition =
                    new Vector3(Mathf.Sin(rad) * radius, item.height, Mathf.Cos(rad) * radius);
                go.transform.localScale = Vector3.one * 0.45f;
                go.GetComponent<MeshRenderer>().sharedMaterial = hologramMat;

                var t = go.AddComponent(targetType);
                var tso = new SerializedObject(t);
                var baseProp = tso.FindProperty("baseColor");
                if (baseProp != null) baseProp.colorValue = item.color;
                tso.ApplyModifiedPropertiesWithoutUndo();
            }

            // ----- 바닥 그리드 (공간 고정 느낌을 주는 기준선) -----
            var grid = new GameObject("Grid");
            grid.transform.SetParent(world.transform, false);
            grid.transform.localPosition = new Vector3(0f, -1.3f, 0f);

            const int lines = 7;
            const float spacing = 1.0f;
            const float half = (lines - 1) * spacing * 0.5f;

            for (int i = 0; i < lines; i++)
            {
                float offset = -half + i * spacing;

                var lx = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lx.name = $"GridX_{i}";
                lx.transform.SetParent(grid.transform, false);
                lx.transform.localPosition = new Vector3(offset, 0f, 0f);
                lx.transform.localScale = new Vector3(0.012f, 0.012f, half * 2f);
                lx.GetComponent<MeshRenderer>().sharedMaterial = gridMat;
                UnityEngine.Object.DestroyImmediate(lx.GetComponent<Collider>());

                var lz = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lz.name = $"GridZ_{i}";
                lz.transform.SetParent(grid.transform, false);
                lz.transform.localPosition = new Vector3(0f, 0f, offset);
                lz.transform.localScale = new Vector3(half * 2f, 0.012f, 0.012f);
                lz.GetComponent<MeshRenderer>().sharedMaterial = gridMat;
                UnityEngine.Object.DestroyImmediate(lz.GetComponent<Collider>());
            }

            // ----- 컨트롤러 -----
            var controllerGo = new GameObject("GTM300Controller");
            controllerGo.AddComponent(readerType);

            var rig = controllerGo.AddComponent(rigType);
            var rso = new SerializedObject(rig);
            SetObjectPropertyContaining(rso, "camerarig", arCamera.transform);
            SetObjectPropertyContaining(rso, "targetobject", world.transform);
            rso.ApplyModifiedPropertiesWithoutUndo();

            var gaze = controllerGo.AddComponent(gazeType);
            var gso = new SerializedObject(gaze);
            SetObjectPropertyContaining(gso, "gazecamera", cam);
            SetObjectPropertyContaining(gso, "reticle", reticle.transform);
            gso.ApplyModifiedPropertiesWithoutUndo();

            // ----- 저장 + 빌드 등록 -----
            System.IO.Directory.CreateDirectory(SceneFolder);
            string scenePath = $"{SceneFolder}/GTM300_ArDemo.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var others = EditorBuildSettings.scenes.Where(x => x.path != scenePath).ToList();
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(scenePath, true) };
            list.AddRange(others);
            EditorBuildSettings.scenes = list.ToArray();

            Debug.Log($"[GTM300] AR 데모 씬 생성 완료: {scenePath}\n" +
                      "  - 주위 6개 홀로그램이 공간에 고정됩니다 (머리를 돌려 찾으세요)\n" +
                      "  - 시야 중앙 조준점을 오브젝트에 1.2초 맞추면 선택됩니다\n" +
                      "  - 카메라를 전혀 사용하지 않습니다. Build Settings 0번에 등록했습니다.");
        }

        /// <summary>Unlit/Color 머티리얼을 만들거나 가져옵니다. (OST 에서 홀로그램처럼 보입니다)</summary>
        private static Material GetOrCreateUnlitMaterial(string name, Color color)
        {
            System.IO.Directory.CreateDirectory("Assets/GTM300/Materials");
            string path = $"Assets/GTM300/Materials/{name}.mat";

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                mat = new Material(shader) { color = color };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.color = color;
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        // =====================================================================
        //  7. 아바타 레이아웃 데모 (마커/카메라 불필요, 실행 즉시 표시)
        // =====================================================================
        [MenuItem("GTM300/7. 아바타 레이아웃 데모 씬 생성", false, 72)]
        public static void BuildAvatarLayoutScene()
        {
            var arCameraPrefab = FindPrefab("ARCamera");
            if (arCameraPrefab == null)
            {
                Debug.LogError("[GTM300] ARCamera 프리팹을 찾지 못했습니다.");
                return;
            }

            var readerType = FindTypeByScriptName("GTM300ImuReader");
            var rigType    = FindTypeByScriptName("GTM300ImuSceneController");
            var gazeType   = FindTypeByScriptName("GTM300GazeInteractor");
            var menuType   = FindTypeByScriptName("GTM300LayoutMenu");
            var btnType    = FindTypeByScriptName("GTM300MenuButton");
            var idleType   = FindTypeByScriptName("GTM300AvatarIdle");

            if (readerType == null || rigType == null || gazeType == null ||
                menuType == null || btnType == null || idleType == null)
            {
                Debug.LogError("[GTM300] 스크립트를 찾지 못했습니다. 컴파일이 끝났는지 확인하세요. " +
                               $"(reader={readerType != null} rig={rigType != null} gaze={gazeType != null} " +
                               $"menu={menuType != null} btn={btnType != null} idle={idleType != null})");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == "Main Camera") UnityEngine.Object.DestroyImmediate(go);
            }
            // ※ Directional Light 는 일부러 남겨둡니다.
            //   Unlit 셰이더를 못 찾아 Standard 로 폴백될 경우 조명이 없으면 전부 까맣게 보입니다.

            var matReticle = GetOrCreateUnlitMaterial("Reticle",  new Color(0.60f, 1.00f, 1.00f));
            var matButton  = GetOrCreateUnlitMaterial("Button",   new Color(0.10f, 0.35f, 0.45f));
            var matEye     = GetOrCreateUnlitMaterial("AvatarEye", new Color(0.03f, 0.05f, 0.08f));

            var slotColors = new[]
            {
                new Color(0.20f, 0.85f, 1.00f),   // 왼쪽
                new Color(0.35f, 1.00f, 0.60f),   // 오른쪽
                new Color(1.00f, 0.80f, 0.25f),   // 상단
                new Color(1.00f, 0.55f, 0.80f),   // 하단
            };

            // ----- ARCamera -----
            var arCamera = (GameObject)PrefabUtility.InstantiatePrefab(arCameraPrefab);
            arCamera.name = "ARCamera";
            arCamera.transform.position = Vector3.zero;
            arCamera.transform.rotation = Quaternion.identity;

            var cam = arCamera.GetComponent<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;   // OST 에서는 검은색 = 투명
                cam.nearClipPlane = 0.05f;
            }

            // ----- 조준점 -----
            var reticle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            reticle.name = "Reticle";
            reticle.transform.SetParent(arCamera.transform, false);
            reticle.transform.localPosition = new Vector3(0f, 0f, 1.5f);
            reticle.transform.localScale = Vector3.one * 0.010f;
            reticle.GetComponent<MeshRenderer>().sharedMaterial = matReticle;
            UnityEngine.Object.DestroyImmediate(reticle.GetComponent<Collider>());

            // ----- HUD (머리에 고정) -----
            var hud = new GameObject("HUD");
            hud.transform.SetParent(arCamera.transform, false);

            const float depth = 1.7f;

            // 상단 메뉴 버튼 4개
            var menuBar = new GameObject("MenuBar");
            menuBar.transform.SetParent(hud.transform, false);

            var buttons = new Component[4];
            float[] xs = { -0.30f, -0.10f, 0.10f, 0.30f };

            for (int i = 0; i < 4; i++)
            {
                var btn = GameObject.CreatePrimitive(PrimitiveType.Cube);
                btn.name = $"Btn_{i}_{LayoutNameOf(i)}";
                btn.transform.SetParent(menuBar.transform, false);
                btn.transform.localPosition = new Vector3(xs[i], 0.44f, depth);
                btn.transform.localScale = new Vector3(0.17f, 0.075f, 0.012f);
                btn.GetComponent<MeshRenderer>().sharedMaterial = matButton;

                var comp = btn.AddComponent(btnType);
                var bso = new SerializedObject(comp);
                var idxProp = bso.FindProperty("index");
                if (idxProp != null) idxProp.intValue = i;
                bso.ApplyModifiedPropertiesWithoutUndo();
                buttons[i] = comp;

                CreateTextPanel(menuBar.transform, LayoutNameOf(i),
                                new Vector3(xs[i], 0.44f, depth - 0.01f),
                                0.16f, 54, TextAnchor.MiddleCenter, Color.white);
            }

            // 슬롯 4개 (한 번에 하나만 켜짐)
            var slotPositions = new[]
            {
                new Vector3(-0.52f, -0.02f, depth),   // 왼쪽
                new Vector3( 0.52f, -0.02f, depth),   // 오른쪽
                new Vector3( 0.00f,  0.18f, depth),   // 상단
                new Vector3( 0.00f, -0.32f, depth),   // 하단
            };

            var slots = new GameObject[4];

            for (int i = 0; i < 4; i++)
            {
                var slot = new GameObject($"Slot_{i}_{LayoutNameOf(i)}");
                slot.transform.SetParent(hud.transform, false);
                slot.transform.localPosition = slotPositions[i];

                BuildAvatar(slot.transform, slotColors[i], matEye, idleType,
                            GetOrCreateUnlitMaterial($"Avatar_{i}", slotColors[i]));

                CreateTextPanel(slot.transform,
                                $"{LayoutNameOf(i)} 배치\n안녕하세요, GTM300 입니다",
                                new Vector3(0f, -0.20f, 0f),
                                0.46f, 42, TextAnchor.UpperCenter, Color.white);

                slots[i] = slot;
            }

            // ----- 컨트롤러 -----
            var controllerGo = new GameObject("GTM300Controller");
            controllerGo.AddComponent(readerType);

            var rig = controllerGo.AddComponent(rigType);
            var rso = new SerializedObject(rig);
            SetObjectPropertyContaining(rso, "camerarig", arCamera.transform);
            rso.ApplyModifiedPropertiesWithoutUndo();

            var gaze = controllerGo.AddComponent(gazeType);
            var gso = new SerializedObject(gaze);
            SetObjectPropertyContaining(gso, "gazecamera", cam);
            SetObjectPropertyContaining(gso, "reticle", reticle.transform);
            gso.ApplyModifiedPropertiesWithoutUndo();

            var menu = controllerGo.AddComponent(menuType);
            var mso = new SerializedObject(menu);
            var slotsProp = mso.FindProperty("slots");
            var btnsProp  = mso.FindProperty("buttons");
            if (slotsProp != null)
            {
                slotsProp.arraySize = 4;
                for (int i = 0; i < 4; i++)
                    slotsProp.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            }
            if (btnsProp != null)
            {
                btnsProp.arraySize = 4;
                for (int i = 0; i < 4; i++)
                    btnsProp.GetArrayElementAtIndex(i).objectReferenceValue = buttons[i];
            }
            mso.ApplyModifiedPropertiesWithoutUndo();

            // 버튼 → 메뉴 역참조
            for (int i = 0; i < 4; i++)
            {
                var bso = new SerializedObject(buttons[i]);
                SetObjectPropertyContaining(bso, "menu", menu);
                bso.ApplyModifiedPropertiesWithoutUndo();
            }

            // ----- 저장 + 빌드 등록 -----
            System.IO.Directory.CreateDirectory(SceneFolder);
            string scenePath = $"{SceneFolder}/GTM300_AvatarLayout.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var others = EditorBuildSettings.scenes.Where(x => x.path != scenePath).ToList();
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(scenePath, true) };
            list.AddRange(others);
            EditorBuildSettings.scenes = list.ToArray();

            Debug.Log($"[GTM300] 아바타 레이아웃 데모 생성 완료: {scenePath}\n" +
                      "  - 상단 버튼 4개(왼쪽/오른쪽/상단/하단)를 1초 응시하면 배치가 바뀝니다\n" +
                      "  - 마커도 카메라도 필요 없습니다. 실행 즉시 표시됩니다\n" +
                      "  - Build Settings 0번에 등록했습니다");
        }

        private static string LayoutNameOf(int i)
        {
            switch (i)
            {
                case 0: return "왼쪽";
                case 1: return "오른쪽";
                case 2: return "상단";
                default: return "하단";
            }
        }

        /// <summary>프리미티브로 만든 간단한 아바타. 머리/몸통/눈 + 미세한 아이들 모션.</summary>
        private static GameObject BuildAvatar(Transform parent, Color color, Material eyeMat,
                                              Type idleType, Material bodyMat)
        {
            var root = new GameObject("Avatar");
            root.transform.SetParent(parent, false);
            root.AddComponent(idleType);

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, -0.085f, 0f);
            body.transform.localScale = new Vector3(0.115f, 0.085f, 0.115f);
            body.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;
            UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 0.045f, 0f);
            head.transform.localScale = Vector3.one * 0.115f;
            head.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;
            UnityEngine.Object.DestroyImmediate(head.GetComponent<Collider>());

            for (int e = 0; e < 2; e++)
            {
                var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                eye.name = e == 0 ? "Eye_L" : "Eye_R";
                eye.transform.SetParent(head.transform, false);
                eye.transform.localPosition = new Vector3(e == 0 ? -0.26f : 0.26f, 0.10f, 0.42f);
                eye.transform.localScale = Vector3.one * 0.24f;
                eye.GetComponent<MeshRenderer>().sharedMaterial = eyeMat;
                UnityEngine.Object.DestroyImmediate(eye.GetComponent<Collider>());
            }

            return root;
        }

        /// <summary>
        /// 월드 스페이스 캔버스 + Text. 폰트는 비워두고 실행 시점에 OS 폰트로 채웁니다.
        /// (에디터 내장 폰트 로드는 Unity 버전에 따라 실패하므로 의도적으로 피합니다)
        /// </summary>
        private static GameObject CreateTextPanel(Transform parent, string text, Vector3 localPos,
                                                  float widthMeters, int fontSize,
                                                  TextAnchor anchor, Color color)
        {
            var go = new GameObject("TextPanel", typeof(Canvas),
                                    typeof(UnityEngine.UI.CanvasScaler),
                                    typeof(UnityEngine.UI.GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            const float refWidth = 600f;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(refWidth, 220f);
            rt.localScale = Vector3.one * (widthMeters / refWidth);

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            textGo.transform.SetParent(go.transform, false);

            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var t = textGo.GetComponent<UnityEngine.UI.Text>();
            t.text = text;
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;

            // t.font 는 비워둡니다. 에디터 내장 폰트 로드는 Unity 버전에 따라 실패하므로
            // 실행 시점에 GTM300RuntimeFont 가 OS 폰트를 넣고 Text 를 켭니다.
            // 폰트가 null 인 채로 렌더되는 구간을 없애기 위해 꺼진 상태로 만듭니다.
            t.enabled = false;

            var fontType = FindTypeByScriptName("GTM300RuntimeFont");
            if (fontType != null)
            {
                textGo.AddComponent(fontType);
            }
            else
            {
                t.enabled = true;   // 보조 스크립트가 없으면 최소한 보이게는 둡니다
                Debug.LogWarning("[GTM300] GTM300RuntimeFont 를 찾지 못했습니다. 텍스트가 안 보일 수 있습니다.");
            }

            return go;
        }

        // =====================================================================
        //  8. 사진 아바타 데모 (화면 중앙 기준, 실행 즉시 표시)
        // =====================================================================
        public const string AvatarTexturePath = "Assets/GTM300/Textures/avatar_01.png";
        private const string KeywordDictionaryAssetPath = "Assets/Resources/GTM300KeywordDictionary.asset";

        [MenuItem("GTM300/8. 사진 아바타 데모 씬 생성", false, 73)]
        public static void BuildPhotoAvatarScene()
        {
            EnsureKeywordDictionary(false);
            var arCameraPrefab = FindPrefab("ARCamera");
            if (arCameraPrefab == null)
            {
                Debug.LogError("[GTM300] ARCamera 프리팹을 찾지 못했습니다.");
                return;
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AvatarTexturePath);
            if (tex == null)
            {
                Debug.LogError($"[GTM300] 아바타 이미지를 찾지 못했습니다: {AvatarTexturePath}");
                return;
            }

            var readerType = FindTypeByScriptName("GTM300ImuReader");
            var rigType    = FindTypeByScriptName("GTM300ImuSceneController");
            var photoType  = FindTypeByScriptName("GTM300PhotoAvatar");
            var tunerType  = FindTypeByScriptName("GTM300RuntimeTuner");

            if (readerType == null || rigType == null || photoType == null || tunerType == null)
            {
                Debug.LogError("[GTM300] 스크립트를 찾지 못했습니다. 컴파일이 끝났는지 확인하세요. " +
                               $"(reader={readerType != null} rig={rigType != null} " +
                               $"photo={photoType != null} tuner={tunerType != null})");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == "Main Camera") UnityEngine.Object.DestroyImmediate(go);
            }

            // ----- ARCamera -----
            var arCamera = (GameObject)PrefabUtility.InstantiatePrefab(arCameraPrefab);
            arCamera.name = "ARCamera";
            arCamera.transform.position = Vector3.zero;
            arCamera.transform.rotation = Quaternion.identity;

            var cam = arCamera.GetComponent<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;   // OST: 검은색 = 투명
                cam.nearClipPlane = 0.05f;
            }

            // ----- HUD (머리에 고정) -----
            var hud = new GameObject("HUD");
            hud.transform.SetParent(arCamera.transform, false);

            const float depth        = 1.6f;   // 눈에서의 거리(m)
            const float avatarHeight = 0.42f;  // 아바타 높이(m)

            float aspect = (float)tex.width / Mathf.Max(1, tex.height);

            // 화면 중앙 기준. 실제 5단계 좌우 배치는 실행 시 글래스 눈 카메라의 Viewport로 계산합니다.
            var avatarGo = CreateRawImagePanel(hud.transform, tex,
                                               new Vector3(0f, -0.20f, depth),
                                               avatarHeight, aspect);
            avatarGo.name = "PhotoAvatar";
            avatarGo.AddComponent(photoType);

            // 자막 (아바타와 독립된 오브젝트 — 따로 켜고 끄고 움직일 수 있어야 합니다)
            var captionPos = new Vector3(0f, -0.20f - avatarHeight * 0.5f - 0.06f, depth);
            var captionGo = CreateTextPanel(hud.transform,
                            "안녕하세요,\n무엇을 도와드릴까요?",
                            captionPos,
                            0.40f, 44, TextAnchor.UpperCenter, Color.white);
            captionGo.name = "Caption";
            var captionTextComp = captionGo.GetComponentInChildren<UnityEngine.UI.Text>(true);

            // ----- 컨트롤러 (디스플레이 활성화 + 양안 구성 + 카메라 미사용) -----
            var controllerGo = new GameObject("GTM300Controller");
            controllerGo.AddComponent(readerType);

            var rig = controllerGo.AddComponent(rigType);
            var rso = new SerializedObject(rig);
            SetObjectPropertyContaining(rso, "camerarig", arCamera.transform);
            rso.ApplyModifiedPropertiesWithoutUndo();

            // 글래스를 쓴 채 PC 키보드로 위치/크기/눈 모드를 실시간 조정합니다.
            var tuner = controllerGo.AddComponent(tunerType);
            var tso = new SerializedObject(tuner);
            SetObjectPropertyContaining(tso, "avatarobject",  avatarGo.transform);
            SetObjectPropertyContaining(tso, "captionobject", captionGo.transform);
            SetObjectPropertyContaining(tso, "captiontext",   captionTextComp);

            var defAvatar  = tso.FindProperty("defaultAvatarPosition");
            var defCaption = tso.FindProperty("defaultCaptionPosition");
            if (defAvatar  != null) defAvatar.vector3Value  = new Vector3(0f, -0.20f, depth);
            if (defCaption != null) defCaption.vector3Value = captionPos;
            tso.ApplyModifiedPropertiesWithoutUndo();

            // 새로 생성하는 씬에도 오프라인 STT와 자막을 연결한다.
            var offlineWhisper = controllerGo.AddComponent<GTM300OfflineWhisperStt>();
            var speechCaption = controllerGo.AddComponent<GTM300KoreanSpeechCaption>();
            speechCaption.captionText = captionTextComp;
            speechCaption.offlineWhisper = offlineWhisper;
            offlineWhisper.speechCaption = speechCaption;

            // ----- 저장 + 빌드 등록 -----
            System.IO.Directory.CreateDirectory(SceneFolder);
            string scenePath = $"{SceneFolder}/GTM300_PhotoAvatar.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var others = EditorBuildSettings.scenes.Where(x => x.path != scenePath).ToList();
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(scenePath, true) };
            list.AddRange(others);
            EditorBuildSettings.scenes = list.ToArray();

            Debug.Log($"[GTM300] 사진 아바타 데모 생성 완료: {scenePath}\n" +
                      $"  - 이미지: {AvatarTexturePath} ({tex.width}x{tex.height})\n" +
                       "  - 화면 중앙 기준으로 실행 즉시 표시됩니다 (마커/카메라 불필요)\n" +
                       "  - Tab 조정대상(아바타/자막) · M 표시 모드 · K 자막 내용\n" +
                       "    방향키 위치 · [,] 크기 · S 저장 · R 초기화 · H 패널 숨기기\n" +
                      "  - Build Settings 0번에 등록했습니다");
        }

        [MenuItem("GTM300/8b. 키워드 사전 생성 또는 열기", false, 74)]
        public static void OpenKeywordDictionary()
        {
            var dictionary = EnsureKeywordDictionary(true);
            if (dictionary == null) return;

            Selection.activeObject = dictionary;
            EditorGUIUtility.PingObject(dictionary);
        }

        private static GTM300KeywordDictionary EnsureKeywordDictionary(bool logResult)
        {
            var dictionary = AssetDatabase.LoadAssetAtPath<GTM300KeywordDictionary>(KeywordDictionaryAssetPath);
            if (dictionary != null) return dictionary;

            dictionary = ScriptableObject.CreateInstance<GTM300KeywordDictionary>();
            AssetDatabase.CreateAsset(dictionary, KeywordDictionaryAssetPath);
            AssetDatabase.SaveAssets();
            if (logResult)
                Debug.Log($"[GTM300-KEYWORD] 키워드 사전 생성: {KeywordDictionaryAssetPath}");
            return dictionary;
        }

        /// <summary>
        /// 월드 스페이스 캔버스 + RawImage. 텍스처를 그대로 쓰므로 Sprite 임포트 설정이 필요 없고,
        /// UI 기본 셰이더가 알파 블렌딩을 해주므로 배경이 투명한 PNG 가 그대로 비칩니다.
        /// </summary>
        private static GameObject CreateRawImagePanel(Transform parent, Texture2D tex,
                                                      Vector3 localPos, float heightMeters, float aspect)
        {
            var go = new GameObject("ImagePanel", typeof(Canvas),
                                    typeof(UnityEngine.UI.CanvasScaler),
                                    typeof(UnityEngine.UI.GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

            const float refHeight = 768f;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(refHeight * aspect, refHeight);
            rt.localScale = Vector3.one * (heightMeters / refHeight);

            var imgGo = new GameObject("RawImage", typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
            imgGo.transform.SetParent(go.transform, false);

            var irt = imgGo.GetComponent<RectTransform>();
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = Vector2.zero;
            irt.offsetMax = Vector2.zero;

            imgGo.GetComponent<UnityEngine.UI.RawImage>().texture = tex;

            return go;
        }

        // =====================================================================
        //  진단
        // =====================================================================
        [MenuItem("GTM300/9. 설치 상태 진단", false, 90)]
        public static void Diagnose()
        {
            var sb = new System.Text.StringBuilder();
            const string expectedUnityVersion = "2022.3.62f1";
            const string photoAvatarScenePath = SceneFolder + "/GTM300_PhotoAvatar.unity";
            bool photoAvatarInBuild = EditorBuildSettings.scenes.Any(x => x.enabled && x.path == photoAvatarScenePath);

            sb.AppendLine("===== GTM300 설치 상태 =====");
            sb.AppendLine($"Unity              : {Application.unityVersion}");
            sb.AppendLine($"Unity 권장 버전    : {expectedUnityVersion} " +
                          (Application.unityVersion.StartsWith(expectedUnityVersion) ? "(일치)" : "(버전 확인 필요)"));
            sb.AppendLine($"Package Name       : {PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android)}");
            sb.AppendLine($"Api Compatibility  : {PlayerSettings.GetApiCompatibilityLevel(BuildTargetGroup.Standalone)}");
            sb.AppendLine($"ARCamera prefab    : {(FindPrefab("ARCamera") != null ? "OK" : "없음")}");
            sb.AppendLine($"ImageTrackable     : {(FindPrefab("ImageTrackable") != null ? "OK" : "없음")}");
            sb.AppendLine($"Configuration      : {(FindConfigurationAsset() != null ? AssetDatabase.GetAssetPath(FindConfigurationAsset()) : "없음")}");
            sb.AppendLine($"ImageTrackerSample : {(FindTypeByScriptName("ImageTrackerSample") != null ? "OK" : "없음")}");
            sb.AppendLine($"PanaceaDevice      : {(FindTypeByScriptName("PanaceaDevice") != null ? "OK" : "없음")}");
            sb.AppendLine("----- 음성·자막 파이프라인 -----");
            sb.AppendLine($"사진 아바타 씬    : {(AssetDatabase.LoadAssetAtPath<SceneAsset>(photoAvatarScenePath) != null ? "OK" : "없음")}");
            sb.AppendLine($"Build Settings     : {(photoAvatarInBuild ? "사진 아바타 씬 등록됨" : "사진 아바타 씬 미등록")}");
            sb.AppendLine($"음성 자막         : {(FindTypeByScriptName("GTM300KoreanSpeechCaption") != null ? "OK" : "없음")}");
            sb.AppendLine($"키워드 추출       : {(FindTypeByScriptName("GTM300KoreanKeywordExtractor") != null ? "OK" : "없음")}");
            sb.AppendLine($"키워드 사전       : {(AssetDatabase.LoadAssetAtPath<GTM300KeywordDictionary>(KeywordDictionaryAssetPath) != null ? "OK" : "없음")}");
            sb.AppendLine($"Windows TTS        : {(FindTypeByScriptName("GTM300WindowsTextToSpeech") != null ? "OK" : "없음")}");
            sb.AppendLine($"상태 패널         : {(FindTypeByScriptName("GTM300SystemStatusPanel") != null ? "OK" : "없음")}");
            sb.AppendLine("실행 후 F5(마이크), F6(예시 자막), F8(상태 패널)로 전체 흐름을 확인하세요.");
            Debug.Log(sb.ToString());
        }
    }
}
