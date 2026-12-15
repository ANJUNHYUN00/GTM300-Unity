// -----------------------------------------------------------------------------
// GTM300KeywordExtractorValidation.cs
// 키워드 규칙 또는 사전을 수정한 뒤 기본 발화 결과를 빠르게 비교합니다.
// -----------------------------------------------------------------------------
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Panacea.GTM300.EditorTools
{
    public static class GTM300KeywordExtractorValidation
    {
        [MenuItem("GTM300/8c. 키워드 추출 기본 발화 검증", false, 75)]
        public static void LogDefaultPhraseResults()
        {
            var report = new StringBuilder();
            report.AppendLine("[GTM300-KEYWORD] 기본 발화 검증 시작");

            var phrases = GTM300KoreanSpeechCaption.DefaultTestPhrases;
            var pt = new GTM300PtLexicon(Application.streamingAssetsPath);
            for (int i = 0; i < phrases.Count; i++)
            {
                var result = pt.Match(phrases[i]) ?? GTM300KoreanKeywordExtractor.Extract(phrases[i]);
                string keywords = string.IsNullOrEmpty(result.DisplayText) ? "(추출 없음)" : result.DisplayText;
                report.AppendLine($"{i + 1:00}. 원문: {phrases[i]}");
                report.AppendLine($"    키워드: {keywords}");
            }

            report.AppendLine("[GTM300-KEYWORD] 검증 종료 — TASK/09_키워드_현장검증.md 기록표에 판정을 남기세요.");
            Debug.Log(report.ToString());
        }
    }
}
