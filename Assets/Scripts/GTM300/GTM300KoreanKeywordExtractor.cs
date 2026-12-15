// -----------------------------------------------------------------------------
// GTM300KoreanKeywordExtractor.cs
// 한국어 STT 문장에서 외부 서비스 없이 읽기 쉬운 핵심어를 추립니다.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Panacea.GTM300
{
    // Per-utterance offsets belong to the original transcript, never the shared manifest.
    public sealed class GTM300SignCue
    {
        public GTM300SignManifestItem Item { get; }
        public string WordId => Item.wordId;
        public int KeywordIndex { get; }
        public int Start { get; }
        public int Length { get; }

        internal GTM300SignCue(GTM300SignManifestItem item, int keywordIndex, int start, int length)
        {
            Item = item;
            KeywordIndex = keywordIndex;
            Start = start;
            Length = length;
        }
    }

    [Serializable]
    public sealed class GTM300KeywordResult
    {
        public string SourceText { get; private set; }
        public string[] Keywords { get; private set; }
        public string DisplayText => GTM300TextUtil.Caption(string.Join("  ", Keywords));

        public GTM300SignCue[] Motions { get; }
        public bool CancelSigns { get; }
        public GTM300KeywordResult(string sourceText, List<string> keywords,
            GTM300SignCue[] motions = null, bool cancelSigns = false)
        {
            SourceText = sourceText ?? "";
            Keywords = keywords.ToArray();
            Motions = motions ?? Array.Empty<GTM300SignCue>();
            CancelSigns = cancelSigns;
        }
    }

    /// <summary>
    /// 규칙 기반 한국어 핵심어 추출기입니다.
    /// 형태소 분석기 없이 작동하므로, 기본 조사·불용어를 제외한 단어를 원래 순서대로 고릅니다.
    /// </summary>
    public class GTM300KoreanKeywordExtractor : MonoBehaviour, IGTM300SpeechResultConsumer
    {
        private const string DictionaryResourcePath = "GTM300KeywordDictionary";

        [Header("Keyword Output")]
        [Range(1, 5)] public int maxKeywordCount = 3;
        [Tooltip("추출하지 못했을 때 원문을 자막에 표시합니다.")]
        public bool fallBackToSourceText = true;

        [Header("Keyword Accuracy")]
        [TextArea(2, 4)]
        [Tooltip("쉼표 또는 줄바꿈으로 구분합니다. 이 목록의 단어는 자막 앞쪽에 우선 표시됩니다.")]
        public string priorityKeywords = "";
        [TextArea(2, 4)]
        [Tooltip("쉼표 또는 줄바꿈으로 구분합니다. 이 목록의 단어는 키워드에서 제외됩니다.")]
        public string excludedKeywords = "";

        [Header("Persistent Dictionary")]
        [Tooltip("비우면 Assets/Resources/GTM300KeywordDictionary.asset을 자동으로 사용합니다.")]
        public GTM300KeywordDictionary keywordDictionary;

        public GTM300KeywordResult LastResult { get; private set; }
        private GTM300PtLexicon pt;
        public event Action<GTM300KeywordResult> OnKeywordsExtracted;

        private static readonly Regex TokenPattern = new Regex(@"[가-힣A-Za-z0-9]+", RegexOptions.Compiled);
        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "이", "그", "저", "것", "수", "등", "및", "또", "더", "좀", "잘", "아주",
            "정말", "너무", "오늘", "내일", "어제", "지금", "여기", "저기", "우리",
            "다시", "조금",
            "제가", "제가요", "나는", "저는", "너는", "그는", "그녀는",
            "은", "는", "이", "가", "을", "를", "에", "의", "와", "과", "도", "만",
            "그리고", "하지만", "그러면", "그래서", "그냥", "무엇", "뭐", "어떤",
            "있습니다", "없습니다", "입니다", "합니다", "해주세요", "주세요", "해줘", "하세요",
            "안녕하세요", "감사합니다", "고맙습니다", "네", "아니요", "예"
        };

        // 긴 조사부터 처리해야 '으로'가 '로'보다 먼저 제거됩니다.
        private static readonly string[] KoreanSuffixes =
        {
            "으로부터", "에게서", "한테서", "이라서", "이어서", "에서는", "에게", "한테",
            "부터", "까지", "처럼", "보다", "으로", "에서", "에는",
            "하고", "이며", "이고", "이랑", "랑", "은", "는", "이", "가", "을", "를",
            "에", "의", "와", "과", "도", "만", "로", "라", "야", "아"
        };

        // 건강 안내에서 자주 나오는 활용형은 사전에 등록한 대표어로 모읍니다.
        // 형태소 분석기 없이도 "아파요"와 "아프다"를 같은 수어 라벨로 연결하기 위한 최소 규칙입니다.
        private static readonly Dictionary<string, string> HealthInflectionMap =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "아파", "아프다" }, { "아파요", "아프다" }, { "아프고", "아프다" }, { "아픕니다", "아프다" },
                { "숨차", "숨차다" }, { "숨차요", "숨차다" }, { "숨이차", "숨차다" }, { "숨이차요", "숨차다" },
                { "피곤해", "피곤하다" }, { "피곤해요", "피곤하다" },
                { "힘들어", "힘들다" }, { "힘들어요", "힘들다" },
                { "아프세요", "아프다" }, { "치료해주세요", "치료" }, { "검사해주세요", "검사" }
            };

        private void Awake()
        {
            try { pt = new GTM300PtLexicon(Application.streamingAssetsPath); }
            catch (Exception ex) { Debug.LogWarning("[GTM300-SIGN] 자막 전용 모드 " + ex.Message); }
            if (keywordDictionary == null)
                keywordDictionary = Resources.Load<GTM300KeywordDictionary>(DictionaryResourcePath);
        }

        private GTM300KeywordResult MatchPt(string text)
        {
            try { return pt?.Match(text); }
            catch (RegexMatchTimeoutException) { Debug.LogWarning("[GTM300-SIGN] 매칭 시간 초과"); return null; }
        }

        // A draft may prepare a decoder, but never publish keywords or replace LastResult.
        internal GTM300SignCue FirstCandidate(string text)
        {
            var match = MatchPt(text);
            return match != null && !match.CancelSigns && match.Motions.Length > 0 ? match.Motions[0] : null;
        }

        public void ReceiveSpeechResult(GTM300SpeechResult result)
        {
            if (result == null || string.IsNullOrWhiteSpace(result.Text)) return;

            LastResult = MatchPt(result.Text) ?? Extract(GTM300TextUtil.Caption(result.Text), Mathf.Min(3, maxKeywordCount),
                                 ParseKeywordList(CombineDictionaryText(true)),
                                 ParseKeywordList(CombineDictionaryText(false)));
            OnKeywordsExtracted?.Invoke(LastResult);

            var tuner = GetComponent<GTM300RuntimeTuner>();
            if (tuner != null)
                tuner.SetExtractedKeywords(LastResult.DisplayText, fallBackToSourceText ? result.Text : "");

            Debug.Log($"[GTM300-KEYWORD] labels={LastResult.Keywords.Length} signs={LastResult.Motions.Length}");
        }

        private string CombineDictionaryText(bool priority)
        {
            string local = priority ? priorityKeywords : excludedKeywords;
            if (keywordDictionary == null) return local;

            string saved = priority ? keywordDictionary.priorityKeywords : keywordDictionary.excludedKeywords;
            if (string.IsNullOrWhiteSpace(saved)) return local;
            if (string.IsNullOrWhiteSpace(local)) return saved;
            return saved + "\n" + local;
        }

        public static GTM300KeywordResult Extract(string sourceText, int maxCount = 3,
                                                  IEnumerable<string> priority = null,
                                                  IEnumerable<string> excluded = null)
        {
            sourceText ??= "";
            var priorityMatches = new List<string>();
            var normalMatches = new List<string>();
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int limit = Mathf.Clamp(maxCount, 1, 5);
            var priorityEntries = ToKeywordList(priority);
            var excludedEntries = ToKeywordList(excluded);
            var priorityTokens = ToSingleWordSet(priorityEntries);
            var excludedTokens = ToExcludedTokenSet(excludedEntries);

            // 복합어는 토큰으로 나누지 않고, 등록한 표현 자체를 먼저 표시합니다.
            foreach (string phrase in priorityEntries)
            {
                if (phrase.IndexOf(' ') < 0) continue;
                if (sourceText.IndexOf(phrase, StringComparison.OrdinalIgnoreCase) < 0) continue;
                AddUnique(priorityMatches, unique, phrase);
                ReservePhraseTokens(unique, phrase);
            }

            foreach (Match match in TokenPattern.Matches(sourceText ?? ""))
            {
                string token = Normalize(match.Value);
                if (string.IsNullOrEmpty(token) || StopWords.Contains(token)) continue;
                if (excludedTokens.Contains(token)) continue;
                if (IsTooShort(token) || unique.Contains(token)) continue;

                if (priorityTokens.Contains(token)) AddUnique(priorityMatches, unique, token);
                else                               AddUnique(normalMatches, unique, token);
            }

            var keywords = new List<string>(priorityMatches);
            foreach (string token in normalMatches)
            {
                if (keywords.Count >= limit) break;
                keywords.Add(token);
            }
            if (keywords.Count > limit) keywords.RemoveRange(limit, keywords.Count - limit);

            return new GTM300KeywordResult(sourceText, keywords);
        }

        private static List<string> ParseKeywordList(string source)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(source)) return result;

            string[] entries = source.Split(new[] { ',', '\n', '\r', ';', '|' },
                                            StringSplitOptions.RemoveEmptyEntries);
            foreach (string entry in entries)
            {
                string phrase = entry.Trim();
                if (!string.IsNullOrWhiteSpace(phrase)) result.Add(phrase);
            }
            return result;
        }

        private static List<string> ToKeywordList(IEnumerable<string> entries)
        {
            var result = new List<string>();
            if (entries == null) return result;

            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string entry in entries)
            {
                string phrase = entry?.Trim();
                if (!string.IsNullOrWhiteSpace(phrase) && unique.Add(phrase)) result.Add(phrase);
            }
            return result;
        }

        private static HashSet<string> ToSingleWordSet(IEnumerable<string> entries)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string entry in entries)
            {
                if (entry.IndexOf(' ') >= 0) continue;
                string token = Normalize(entry);
                if (!string.IsNullOrWhiteSpace(token)) result.Add(token);
            }
            return result;
        }

        private static HashSet<string> ToExcludedTokenSet(IEnumerable<string> entries)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string entry in entries)
            {
                foreach (Match match in TokenPattern.Matches(entry))
                {
                    string token = Normalize(match.Value);
                    if (!string.IsNullOrWhiteSpace(token)) result.Add(token);
                }
            }
            return result;
        }

        private static void AddUnique(List<string> target, HashSet<string> unique, string value)
        {
            if (unique.Add(value)) target.Add(value);
        }

        private static void ReservePhraseTokens(HashSet<string> unique, string phrase)
        {
            foreach (Match match in TokenPattern.Matches(phrase))
            {
                string token = Normalize(match.Value);
                if (!string.IsNullOrWhiteSpace(token)) unique.Add(token);
            }
        }

        private static string Normalize(string token)
        {
            string word = token.Trim();
            if (HealthInflectionMap.TryGetValue(word, out string canonical)) return canonical;
            foreach (string suffix in KoreanSuffixes)
            {
                if (!word.EndsWith(suffix, StringComparison.Ordinal) || word.Length <= suffix.Length + 1)
                    continue;

                word = word.Substring(0, word.Length - suffix.Length);
                break;
            }
            if (HealthInflectionMap.TryGetValue(word, out canonical)) return canonical;
            return word;
        }

        private static bool IsTooShort(string token)
        {
            if (token.Length >= 2) return false;
            return !char.IsDigit(token[0]);
        }
    }
}
