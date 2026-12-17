// -----------------------------------------------------------------------------
// GTM300HealthSignLabelCatalog.cs
// AIHub 수어 전체단어 라벨 목록에서 확인한 건강·운동 보조 라벨의 런타임 카탈로그입니다.
// 라벨 목록만으로는 영상을 재생할 수 없으므로, 실제 영상 데이터가 연결될 때의 안정적인 키입니다.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Panacea.GTM300
{
    public enum GTM300SignLabelAvailability { Exact, Related, Missing }

    [Serializable]
    public sealed class GTM300HealthSignLabel
    {
        public string spokenKeyword;
        public string aiHubLabel;
        public string wordId;
        public GTM300SignLabelAvailability availability;
    }

    [CreateAssetMenu(fileName = "GTM300HealthSignLabelCatalog", menuName = "GTM300/Health Sign Label Catalog")]
    public sealed class GTM300HealthSignLabelCatalog : ScriptableObject
    {
        public List<GTM300HealthSignLabel> labels = new List<GTM300HealthSignLabel>();

        public List<GTM300HealthSignLabel> Resolve(string text, int maximum = 3)
        {
            var result = new List<GTM300HealthSignLabel>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            foreach (var label in labels)
            {
                if (label == null || label.availability == GTM300SignLabelAvailability.Missing) continue;
                if (string.IsNullOrEmpty(label.spokenKeyword) ||
                    text.IndexOf(label.spokenKeyword, StringComparison.OrdinalIgnoreCase) < 0) continue;
                result.Add(label);
                if (result.Count >= Mathf.Clamp(maximum, 1, 3)) break;
            }
            return result;
        }
    }
}
