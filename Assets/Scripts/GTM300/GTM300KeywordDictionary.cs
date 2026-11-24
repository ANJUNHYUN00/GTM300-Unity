// -----------------------------------------------------------------------------
// GTM300KeywordDictionary.cs
// 프로젝트에 저장되는 키워드 사전 자산입니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    [CreateAssetMenu(fileName = "GTM300KeywordDictionary",
                     menuName = "GTM300/Keyword Dictionary",
                     order = 300)]
    public class GTM300KeywordDictionary : ScriptableObject
    {
        [TextArea(3, 8)]
        [Tooltip("쉼표 또는 줄바꿈으로 구분합니다. 복합어도 그대로 입력할 수 있습니다.")]
        public string priorityKeywords = "";

        [TextArea(3, 8)]
        [Tooltip("쉼표 또는 줄바꿈으로 구분합니다. 입력한 표현은 키워드 자막에서 제외합니다.")]
        public string excludedKeywords = "";
    }
}
