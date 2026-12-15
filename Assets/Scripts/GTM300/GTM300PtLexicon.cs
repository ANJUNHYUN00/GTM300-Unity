using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Panacea.GTM300
{
    [Serializable]
    public sealed class GTM300SignManifestItem
    {
        public string wordId, label, pattern, path;
        [NonSerialized] public Regex Matcher;
        public bool HasMotion => !string.IsNullOrEmpty(path);
    }

    [Serializable]
    public sealed class GTM300SignManifest
    {
        public int version;
        public string source;
        public GTM300SignManifestItem[] items;
    }

    // 촬영 카드 번호는 AIHub WRD 번호와 별개다. 화면과 재생기가 같은 결과를 공유한다.
    public sealed class GTM300PtLexicon
    {
        public readonly GTM300SignManifestItem[] Items;
        public readonly string Root;
        public const int Limit = 3;
        public const string StopId = "75";
        private static readonly Regex Negated = new Regex(
            @"(?:지(?:는)?(?:마|말|않|못)|안(?:아프|아파|괜찮|쉬|멈|어지|좋|할|돼|하|됩|앉|올|내|버티|되|된|됩|빼)|못하|하지말|지말|아니|말고|말아|않아|않습|금지)");
        public static readonly string[] Phrases =
        {
            "내려갈 때 숨을 들이마시고, 올라올 때 내쉬세요.",
            "천천히 내려가세요. 올라올 때는 빠르게!",
            "좋아요, 5개 남았어요. 조금만 더!",
            "플랭크 10초 남았어요. 버티세요!",
            "가슴이 바닥에 닿기 직전까지 내려가세요.",
            "무릎이 안으로 들어가요. 바깥으로 밀어주세요.",
            "엉덩이가 너무 올라갔어요. 몸을 일직선으로 만드세요.",
            "발뒤꿈치가 떠요. 발바닥 전체로 바닥을 밀어주세요.",
            "바를 내릴 때 숨을 마시고, 밀어 올릴 때 내쉬세요.",
            "이번 세트는 무게를 올릴게요. 5kg 더 추가합니다.",
            "힘들면 제가 잡아드릴게요. 끝까지 밀어보세요!",
            "팔꿈치를 모으고 바를 천천히 내리세요.",
            "허리 펴세요! 등이 굽었어요.",
            "손목이 꺾였어요. 곧게 세워주세요.",
            "의자를 한 칸 낮출게요. 핀은 40kg에 꽂으세요.",
            "끝까지 당겼다가 천천히 돌아오세요.",
            "날개뼈를 모으고 가슴을 펴세요.",
            "어깨 으쓱하지 마세요. 힘을 빼세요.",
            "멈추세요! 바를 내려놓으세요.",
            "어디가 아프세요? 무리하지 마세요.",
            "어지러우세요? 앉아서 숨 고르세요.",
            "잠깐 쉬어갈까요? 1분 쉬고 할게요."
        };

        public static readonly int[] DemoOrder = { 3, 4, 7, 10, 15, 19, 20, 21, 22, 2 };

        private static readonly Regex NonWord = new Regex(@"[^가-힣A-Za-z0-9]");
        private static readonly string[] CompactPhrases = Array.ConvertAll(Phrases, p => NonWord.Replace(p, ""));

        // Restricted to endpoint timing. Never substitute a stored sentence for speech.
        public static bool HasSentenceBoundary(string transcript)
        {
            if (string.IsNullOrWhiteSpace(transcript)) return false;
            string text = NonWord.Replace(transcript, "");
            if (text.Length < 8) return false;
            foreach (string phrase in CompactPhrases)
            {
                if (text.Length * 3 < phrase.Length * 2 || phrase.Length < 8) continue;
                if (string.CompareOrdinal(text, text.Length-2, phrase, phrase.Length-2, 2) != 0) continue;
                if (string.CompareOrdinal(text, 0, phrase, 0, 2) != 0)
                {
                    // A false start or a missed boundary must not absorb the next
                    // complete instruction. Only consider an exact tail here.
                    if (text.EndsWith(phrase, StringComparison.Ordinal)) return true;
                    if (text.Length == phrase.Length && (text[0] == phrase[0] || text[1] == phrase[1]) &&
                        string.CompareOrdinal(text, 2, phrase, 2, text.Length-2) == 0) return true;
                    if (phrase.Length >= 15 && Math.Abs(text.Length-phrase.Length) <= 2 &&
                        string.CompareOrdinal(text, text.Length-6, phrase, phrase.Length-6, 6) == 0 &&
                        Distance(text, phrase) <= 2) return true;
                    continue;
                }
                // A recognition error before the final syllables need not join two
                // instructions. Only the timing changes, never the words or sign IDs.
                int matched = 0;
                for (int i = 3; i <= 6; ++i)
                    if (text[text.Length-i] == phrase[phrase.Length-i]) matched++;
                if (matched >= 2 || (matched >= 1 && text.Length >= phrase.Length)) return true;
            }
            return false;
        }

        internal static string Compact(string text) =>
            new string(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        internal static int Distance(string a, string b)
        {
            var row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int previous = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int old = row[j];
                    row[j] = Math.Min(Math.Min(row[j-1], old)+1, previous+(a[i-1] == b[j-1] ? 0 : 1));
                    previous = old;
                }
            }
            return row[b.Length];
        }

        public GTM300PtLexicon(string root)
        {
            Root = root;
            var manifest = JsonUtility.FromJson<GTM300SignManifest>(
                File.ReadAllText(Path.Combine(root, "SignVideos/SignManifest.json")));
            if (manifest == null || manifest.version != 2 || manifest.items == null)
                throw new InvalidDataException("PT 매니페스트 형식 오류");
            Items = manifest.items;
            var ids = new HashSet<string>();
            foreach (var entry in Items)
            {
                if (entry == null || !Regex.IsMatch(entry.wordId ?? "", @"^\d{2}[bq]?$") ||
                    !ids.Add(entry.wordId) || string.IsNullOrWhiteSpace(entry.label) ||
                    string.IsNullOrWhiteSpace(entry.pattern) ||
                    (entry.HasMotion && entry.path != "SignVideos/PT/" + entry.wordId + ".mp4"))
                    throw new InvalidDataException("PT 항목 오류 " + entry?.wordId);
                entry.Matcher = new Regex(entry.pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
            }
        }

        public GTM300KeywordResult Match(string text)
        {
            // All offsets are measured on the same plain text the HUD presents.
            text = GTM300TextUtil.Caption(text);
            if (string.IsNullOrWhiteSpace(text)) return null;
            var hits = new List<(int index, int length, GTM300SignManifestItem item)>();
            string folded = text.Normalize().ToLowerInvariant();
            var positions = new List<int>(folded.Length);
            for (int i = 0; i < folded.Length; ++i)
                if (!char.IsWhiteSpace(folded[i])) positions.Add(i);
            string normalized = Regex.Replace(folded, @"\s+", "");
            // Whisper can split 무리 as 물이 in this specific phrase. Never rewrite the transcript.
            normalized = Regex.Replace(normalized, @"(어디가아프세요[?.!,]?)물이(?=하지마세요)", "$1무리");
            // 부정된 동작을 긍정으로 표시하지 않는다. 등록된 금지 표현은 하나의 의미 단위다.
            string checkedText = Regex.Replace(normalized, @"무리(는)?하지(는)?(마|말|않)|으쓱하지마", "");
            if (Negated.IsMatch(checkedText))
                return new GTM300KeywordResult(text, new List<string>(), cancelSigns: true);
            foreach (var item in Items)
            {
                var match = item.Matcher.Match(normalized);
                if (match.Success) hits.Add((match.Index, match.Length, item));
            }
            if (hits.Count == 0) return null;
            hits.Sort((x, y) => x.index != y.index ? x.index.CompareTo(y.index) : y.length.CompareTo(x.length));
            int end = -1;
            var choices = new List<(int index, int length, GTM300SignManifestItem item)>();
            foreach (var h in hits)
            {
                if (h.index < end) continue;
                end = h.index + h.length;
                choices.Add(h);
            }
            var selected = choices.FindAll(h => h.item.HasMotion);
            if (selected.Count < 2)
                foreach (var choice in choices)
                    if (!choice.item.HasMotion && selected.Count < Limit) selected.Add(choice);
            selected.Sort((a, b) => a.index.CompareTo(b.index));
            // A stop supersedes earlier cues, even past the three-keyword limit.
            int stop = selected.FindIndex(x => x.item.wordId == StopId);
            if (stop > 0) selected.RemoveRange(0, stop);
            var labels = new List<string>();
            var motions = new List<GTM300SignCue>();
            foreach (var choice in selected)
            {
                if (labels.Count == Limit) break;
                labels.Add(choice.item.label);
                if (!choice.item.HasMotion) continue;
                int start = 0, length = 0;
                // If normalization changed character offsets, highlight only the chip.
                if (folded.Length == text.Length && normalized.Length == positions.Count)
                {
                    start = positions[choice.index];
                    int after = choice.index + choice.length;
                    int limit = positions[after-1] + 1;
                    // Include inflections such as "남았어요", but never extend into
                    // another match when speech recognition omits spaces.
                    int next = choices.FindIndex(c => c.index >= after);
                    int stopAt = next < 0 ? text.Length : positions[choices[next].index];
                    int tail = limit;
                    while (tail < stopAt && text[tail] >= '가' && text[tail] <= '힣') tail++;
                    length = (tail-limit <= 4 ? tail : limit) - start;
                }
                motions.Add(new GTM300SignCue(choice.item, labels.Count-1, start, length));
            }
            return new GTM300KeywordResult(text, labels, motions.ToArray());
        }
    }
}
