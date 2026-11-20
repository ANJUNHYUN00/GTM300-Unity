// -----------------------------------------------------------------------------
//  GTM300RuntimeFont.cs
//  Text 컴포넌트에 실행 시점 OS 폰트를 넣고 활성화합니다.
//
//  왜 필요한가:
//   에디터에서 폰트를 묶으면(Arial.ttf / LegacyRuntime.ttf) Unity 버전에 따라
//   로드에 실패하면서 예외가 나고 씬 생성 자체가 중단됩니다.
//   그래서 폰트를 비워둔 채 씬을 만들고, 여기서 Awake 에 채웁니다.
//   폰트가 null 인 상태로 렌더링되는 구간이 없도록 Text 는 꺼진 채 생성되고
//   폰트를 넣은 뒤에 켜집니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    [RequireComponent(typeof(UnityEngine.UI.Text))]
    public class GTM300RuntimeFont : MonoBehaviour
    {
        private void Awake()
        {
            var text = GetComponent<UnityEngine.UI.Text>();
            if (text == null) return;

            var font = GTM300TextUtil.GetFont();
            if (font != null)
            {
                text.font = font;
            }
            else
            {
                Debug.LogWarning($"[GTM300-UI] '{name}' 에 넣을 폰트를 찾지 못했습니다.");
            }

            text.enabled = true;
        }
    }
}
