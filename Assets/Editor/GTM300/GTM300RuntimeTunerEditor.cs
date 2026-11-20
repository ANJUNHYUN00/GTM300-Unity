// -----------------------------------------------------------------------------
//  GTM300RuntimeTunerEditor.cs
//  GTM300RuntimeTuner 의 Inspector 에 버튼을 붙입니다.
//
//   Play 중   : 저장 / 저장값 불러오기 / 기본값 되돌리기
//   Play 아님 : 빌드 앱이나 Play 에서 S 로 저장한 json 을 씬 기본값으로 굳히기
//               → Play 를 멈추면 사라지는 값을 씬에 남길 때 씁니다.
//
//  ※ 아바타와 자막이 각각 독립된 위치/배율을 가지므로 둘 다 반영합니다.
// -----------------------------------------------------------------------------
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Panacea.GTM300.EditorTools
{
    [CustomEditor(typeof(GTM300RuntimeTuner))]
    public class GTM300RuntimeTunerEditor : Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var tuner = (GTM300RuntimeTuner)target;
            EditorGUILayout.Space();

            if (Application.isPlaying)
            {
                EditorGUILayout.HelpBox(
                    "실행 중입니다. 키보드(Tab/방향키/C/V/1·2·3)로 바꾼 값을 저장하거나 되돌릴 수 있습니다.",
                    MessageType.Info);

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("저장"))            tuner.Save();
                if (GUILayout.Button("저장값 불러오기"))  tuner.LoadSaved();
                if (GUILayout.Button("기본값"))          tuner.ResetToDefault();
                EditorGUILayout.EndHorizontal();
                return;
            }

            if (GUILayout.Button("저장된 값을 씬 기본값으로 반영"))
            {
                ApplySavedToDefaults(tuner);
            }

            EditorGUILayout.LabelField(GTM300RuntimeTuner.SavePath, EditorStyles.miniLabel);
        }

        private static void ApplySavedToDefaults(GTM300RuntimeTuner tuner)
        {
            var s = GTM300RuntimeTuner.ReadSaved();
            if (s == null)
            {
                EditorUtility.DisplayDialog(
                    "GTM300",
                    $"저장된 값이 없습니다.\n\n{GTM300RuntimeTuner.SavePath}\n\n" +
                    "빌드한 앱이나 Play 모드에서 S 키로 먼저 저장하세요.",
                    "확인");
                return;
            }

            Undo.RecordObject(tuner, "Apply GTM300 Saved Layout");

            tuner.defaultAvatarPosition  = new Vector3(s.ax, s.ay, s.az);
            tuner.defaultCaptionPosition = new Vector3(s.cx, s.cy, s.cz);
            tuner.defaultAvatarScale     = Mathf.Max(0.1f, s.aScale);
            tuner.defaultCaptionScale    = Mathf.Max(0.1f, s.cScale);
            tuner.defaultEyeMode         = (GTM300EyeMode)Mathf.Clamp(s.eyeMode, 0, 2);
            tuner.defaultComponentMode   = (GTM300RuntimeTuner.ComponentMode)Mathf.Clamp(s.componentMode, 0, 2);
            tuner.defaultCaptionMode     = (GTM300RuntimeTuner.CaptionMode)Mathf.Clamp(s.captionMode, 0, 1);

            EditorUtility.SetDirty(tuner);
            EditorSceneManager.MarkSceneDirty(tuner.gameObject.scene);

            Debug.Log($"[GTM300] 씬 기본값 반영 완료 — 아바타 {tuner.defaultAvatarPosition} x{tuner.defaultAvatarScale:F2}, " +
                      $"자막 {tuner.defaultCaptionPosition} x{tuner.defaultCaptionScale:F2}, " +
                      $"눈={tuner.defaultEyeMode}, 구성={tuner.defaultComponentMode}, 자막={tuner.defaultCaptionMode}. " +
                      "씬을 저장(Ctrl+S)하세요.");
        }
    }
}
