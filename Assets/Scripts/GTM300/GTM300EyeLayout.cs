// -----------------------------------------------------------------------------
//  GTM300EyeLayout.cs
//  PanaceaDevice.SetWearableEye() 가 만든 EyeLeft / EyeRight 카메라의 출력 방식을 정합니다.
//
//  "사람이 두 명으로 보임" 문제
//   SetWearableEye 는 1920x1080 한 화면을 좌/우 반씩 나눠(Side-by-Side) 그립니다.
//   글래스가 이 화면을 두 눈에 똑같이 보여주면(2D 모드) 좌/우 반쪽이 둘 다 보여서
//   아바타가 두 명이 됩니다. 한쪽 눈 카메라를 전체 화면으로 쓰면 한 명으로 보입니다.
//   → 기본값은 LeftOnly. 글래스를 3D(SBS) 모드로 바꿨을 때만 Stereo 를 쓰세요.
//
//  눈 카메라는 런타임에 생기므로, 아직 없으면 Apply() 가 false 를 돌려줍니다.
//  호출하는 쪽에서 나중에 다시 부르면 됩니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    public enum GTM300EyeMode { Stereo = 0, LeftOnly = 1, RightOnly = 2 }

    public static class GTM300EyeLayout
    {
        private static Camera eyeLeft, eyeRight;

        public static bool HasEyes => Find();
        internal static Camera OtherActiveEye(Camera reference)
        {
            var other = reference == eyeLeft ? eyeRight : reference == eyeRight ? eyeLeft : null;
            return other != null && other.isActiveAndEnabled ? other : null;
        }

        /// <summary>눈 카메라를 찾아 모드를 적용했으면 true.</summary>
        public static bool Apply(GTM300EyeMode mode)
        {
            if (!Find()) return false;

            switch (mode)
            {
                case GTM300EyeMode.Stereo:
                    eyeLeft.enabled  = true;  eyeLeft.rect  = new Rect(0f,   0f, 0.5f, 1f);
                    eyeRight.enabled = true;  eyeRight.rect = new Rect(0.5f, 0f, 0.5f, 1f);
                    break;

                case GTM300EyeMode.LeftOnly:
                    eyeLeft.enabled  = true;  eyeLeft.rect  = new Rect(0f, 0f, 1f, 1f);
                    eyeRight.enabled = false;
                    break;

                case GTM300EyeMode.RightOnly:
                    eyeRight.enabled = true;  eyeRight.rect = new Rect(0f, 0f, 1f, 1f);
                    eyeLeft.enabled  = false;
                    break;
            }

            Debug.Log($"[GTM300-EYE] 눈 모드 = {mode}");
            return true;
        }

        private static bool Find()
        {
            // Camera.allCameras 는 꺼진 카메라를 빼고 돌려주므로 한쪽 눈을 끈 뒤에는 못 찾습니다.
            // GameObject.Find 는 GameObject 만 켜져 있으면 찾습니다.
            if (eyeLeft == null)  eyeLeft  = FindCamera("EyeLeft");
            if (eyeRight == null) eyeRight = FindCamera("EyeRight");
            return eyeLeft != null && eyeRight != null;
        }

        private static Camera FindCamera(string name)
        {
            var go = GameObject.Find(name);
            return go != null ? go.GetComponent<Camera>() : null;
        }
    }
}
