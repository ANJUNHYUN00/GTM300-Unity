// -----------------------------------------------------------------------------
//  GTM300LayoutMenu.cs
//  아바타를 시야의 어느 위치에 띄울지 4가지를 비교하는 레이아웃 테스터.
//
//   0 = 왼쪽   1 = 오른쪽   2 = 상단   3 = 하단
//
//  상단 메뉴 버튼을 1초간 응시하면 해당 배치로 전환됩니다.
//  마커도 카메라도 필요 없습니다. 실행하면 바로 뜹니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300LayoutMenu : MonoBehaviour
    {
        [Header("Slots (0=왼쪽 1=오른쪽 2=상단 3=하단)")]
        public GameObject[] slots = new GameObject[4];

        [Header("Menu Buttons")]
        public GTM300MenuButton[] buttons = new GTM300MenuButton[4];

        [Header("Start")]
        [Tooltip("시작할 때 선택되어 있을 레이아웃")]
        public int defaultLayout = 0;

        [Header("Appear Animation")]
        public float popDuration = 0.25f;

        public static readonly string[] LayoutNames = { "왼쪽", "오른쪽", "상단", "하단" };

        private int currentIndex = -1;
        private Coroutine popRoutine;

        private void Start()
        {
            // 에디터에서 폰트를 묶지 않고 실행 시점에 OS 폰트를 채웁니다.
            GTM300TextUtil.ApplyFont(gameObject);
            foreach (var s in slots) GTM300TextUtil.ApplyFont(s);

            SelectLayout(Mathf.Clamp(defaultLayout, 0, slots.Length - 1));
        }

        public void SelectLayout(int index)
        {
            if (index < 0 || index >= slots.Length) return;
            if (index == currentIndex) return;

            currentIndex = index;

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null) slots[i].SetActive(i == index);
            }

            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null) buttons[i].SetSelected(i == index);
            }

            if (slots[index] != null)
            {
                if (popRoutine != null) StopCoroutine(popRoutine);
                popRoutine = StartCoroutine(Pop(slots[index].transform));
            }

            Debug.Log($"[GTM300-UI] 레이아웃 전환: {LayoutNames[index]}");
        }

        /// <summary>나타날 때 살짝 커지는 연출.</summary>
        private System.Collections.IEnumerator Pop(Transform t)
        {
            Vector3 target = Vector3.one;
            float elapsed = 0f;

            while (elapsed < popDuration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / popDuration);
                // 살짝 오버슈트
                float s = Mathf.Sin(k * Mathf.PI * 0.5f) * 1.08f;
                if (k >= 1f) s = 1f;
                t.localScale = target * s;
                yield return null;
            }

            t.localScale = target;
        }
    }
}
