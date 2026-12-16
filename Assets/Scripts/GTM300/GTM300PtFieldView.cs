using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Phase = Panacea.GTM300.GTM300PtFieldCheck.Phase;

namespace Panacea.GTM300
{
    // A desktop overlay on display 0 only. Never put the reference phrase in
    // the world-space canvases rendered by the two glasses cameras.
    internal sealed class GTM300PtFieldView
    {
        private static readonly Color Mint = new Color(.56f, .97f, .91f);
        private static readonly Color Muted = new Color(.69f, .78f, .87f);
        private static readonly Color Amber = new Color(1f, .79f, .48f);
        private static readonly Color Track = new Color(.27f, .37f, .48f);
        private readonly List<Material> materials = new List<Material>();
        private readonly GameObject overlay;
        private readonly RectTransform panel;
        private readonly Text count, mode, state, target, detail, result, timing, primary, secondary, close;
        private readonly Image[] steps = new Image[GTM300PtFieldCheck.Order.Length];
        private readonly Image[] levels = new Image[21];
        private readonly RectTransform meter, action;
        private readonly Shader glass = Resources.Load<Shader>("GTM300Glass");
        private int width, height;
        private bool onRight;
        private int lastIndex = -1;
        private Phase previous;
        private string lastNotice;
        private float lastFirstMs;
        internal bool PrimaryClicked => Hit(action);
        internal bool SecondaryClicked => Hit(secondary.rectTransform);
        internal bool CloseClicked => Hit(close.rectTransform);
        internal bool RecheckClicked => Hit(detail.rectTransform) || Hit(result.rectTransform);

        private static bool Hit(RectTransform element) =>
            Input.GetMouseButtonDown(0) && element.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(element, Input.mousePosition);

        private static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.pivot = rect.anchorMin = rect.anchorMax = new Vector2(0,1);
            rect.sizeDelta = new Vector2(w,h);
            rect.anchoredPosition = new Vector2(x,-y);
            return rect;
        }

        private void Pane(RectTransform rect, float radius, bool active)
        {
            var img = rect.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            var mat = new Material(glass);
            mat.SetVector("_Shape", new Vector4(rect.rect.width, rect.rect.height, radius, active ? 1 : 0));
            mat.SetFloat("_Active", active ? 1 : 0);
            materials.Add(mat);
            img.material = mat;
        }

        private static Text Label(RectTransform rect, int size, Color color, string value = "", bool bold = false)
        {
            var t = rect.gameObject.AddComponent<Text>();
            t.font = GTM300TextUtil.GetFont();
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.fontSize = t.resizeTextMaxSize = size;
            t.resizeTextMinSize = 14;
            t.resizeTextForBestFit = true;
            t.color = color;
            t.text = value;
            t.raycastTarget = false;
            t.alignment = TextAnchor.MiddleLeft;
            t.supportRichText = false;
            return t;
        }

        internal GTM300PtFieldView()
        {
            overlay = new GameObject("PT Field Check", typeof(RectTransform), typeof(Canvas));
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.targetDisplay = 0;
            canvas.sortingOrder = 40;
            panel = Rect(overlay.transform, "Guide", 0,0,430,482);
            Pane(panel, 32, false);
            Label(Rect(panel,"Title",28,19,152,42),26,Color.white,"현장 점검",true);
            count = Label(Rect(panel,"Number",164,21,100,40),19,Mint,"",true);
            close = Label(Rect(panel,"Close",304,18,98,44),17,Muted,"닫기   F9");
            close.alignment = TextAnchor.MiddleRight;
            for (int i=0; i<steps.Length; ++i)
                steps[i] = Rect(panel,"Step",28+i*38,74,32,5).gameObject.AddComponent<Image>();
            mode = Label(Rect(panel,"Input",28,90,374,35),17,Muted);
            state = Label(Rect(panel,"Prompt",28,134,374,32),19,Mint,"",true);
            target = Label(Rect(panel,"Reference",28,170,374,92),26,Color.white,"",true);
            meter = Rect(panel,"Input level",28,307,374,42);
            for (int i=0; i<levels.Length; ++i)
                levels[i] = Rect(meter,"Level",i*18,8,13,26).gameObject.AddComponent<Image>();
            detail = Label(Rect(panel,"Detail",28,266,374,28),17,Muted);
            result = Label(Rect(panel,"Transcript",28,295,374,70),21,Color.white);
            timing = Label(Rect(panel,"Time",28,365,374,34),17,Muted);
            action = Rect(panel,"Action",28,413,192,48);
            Pane(action, 21, true);
            primary = Label(Rect(action,"Label",5,0,182,48),18,new Color(.035f,.13f,.18f),"",true);
            primary.alignment = TextAnchor.MiddleCenter;
            secondary = Label(Rect(panel,"Secondary",230,413,172,48),17,Mint);
            secondary.alignment = TextAnchor.MiddleRight;
        }

        internal void SetVisible(bool visible)
        {
            overlay.SetActive(visible);
            lastIndex = -1;
        }

        private static string Seconds(float ms) => ms < 0 ? "—" : $"{ms/1000:F2}초";

        internal void Refresh(GTM300PtFieldCheck check, bool guideOnRight)
        {
            if (width != Screen.width || height != Screen.height || onRight != guideOnRight)
            {
                onRight = guideOnRight;
                width = Screen.width;
                height = Screen.height;
                float scale = Mathf.Min(width/1440f, height/810f);
                panel.localScale = Vector3.one * scale;
                float x = onRight ? width - (panel.rect.width + 24)*scale : 24*scale;
                panel.anchoredPosition = new Vector2(x, -24*scale);
            }
            var mic = check.Mic;
            if (check.State == Phase.Listen)
            {
                state.text = mic.IsTranscribing ? "자막을 확정하고 있어요" :
                    mic.SpeechUnderway ? "듣고 있어요" : "아래 문장을 읽어 주세요";
                secondary.gameObject.SetActive(mic.CanChangeVocabulary);
                float ratio = mic.InputLevel / Mathf.Max(.0001f,mic.DetectionThreshold);
                for (int i=0; i<levels.Length; ++i)
                    levels[i].color = i == 7 ? Color.white : i < ratio*7 ? Mint : Track;
            }
            float firstMs = check.Current?.firstMs ?? -1;
            if (lastIndex == check.Index && previous == check.State &&
                lastNotice == check.Notice && firstMs == lastFirstMs) return;
            lastFirstMs = firstMs;
            lastIndex = check.Index;
            previous = check.State;
            lastNotice = check.Notice;
            bool summary = check.State == Phase.Summary;
            bool review = check.State == Phase.Review;
            bool listen = check.State == Phase.Listen;
            count.text = summary ? "완료" : $"{lastIndex+1:00} / {steps.Length}";
            for (int i=0; i<steps.Length; ++i)
                steps[i].color = i == lastIndex ? Color.white : i >= check.Results.Count ? Track :
                    check.Results[i].played && check.Results[i].Exact ? Mint : Amber;
            mode.text = (mic.StudyVocabulary ? "지정 10문장" : "일반 PT") +
                (check.ExternalDisplay ? "       외부 화면 출력" : "       PC 화면 출력");
            meter.gameObject.SetActive(listen);
            action.gameObject.SetActive(review || summary);
            secondary.gameObject.SetActive(review || summary || (listen && mic.CanChangeVocabulary));
            secondary.text = "건너뛰기   N";
            state.color = Mint;
            if (summary)
            {
                var rows = check.Results;
                string[] again = rows.Where(x => !x.Exact || !x.played).Select(x => x.number.ToString()).ToArray();
                state.text = "점검 결과";
                target.text = $"자막 일치   {rows.Count(x=>x.Exact)} / {rows.Count}\n수어 일치   {rows.Count(x=>x.played)} / {rows.Count}";
                detail.text = check.Notice ?? (again.Length == 0 ? "모든 문장과 수어가 일치했어요" : "다시 확인할 원문 번호");
                result.text = again.Length != 0 ? string.Join(", ",again) + "\n다시 읽기   Backspace" :
                    check.SavedPath != null ? Path.GetFileName(check.SavedPath) : "음성과 원문은 저장하지 않아요.";
                float lag = rows.Where(row=>!row.skipped).Select(row=>row.captionMs).DefaultIfEmpty(-1).Average();
                float wait = rows.Where(row=>row.firstMs>=0).Select(row=>row.firstMs).DefaultIfEmpty(-1).Average();
                timing.text = $"평균   자막 {Seconds(lag)}    이후 첫 수어 {Seconds(wait)}";
                primary.text = "새 점검   Enter";
                secondary.text = check.SavedPath == null ? "결과 저장   E" : "폴더 열기   E";
                return;
            }
            // Keep a short second instruction together, including "조금만 더!".
            string phrase = check.Target;
            int pause = phrase.IndexOfAny(new[] {'.','!','?'});
            target.text = pause > 0 && pause+2 < phrase.Length && phrase[pause+1] == ' '
                ? phrase.Substring(0,pause+1)+"\n"+phrase.Substring(pause+2) : phrase;
            primary.text = lastIndex+1 == steps.Length ? "결과 보기   Enter" : "다음 문장   Enter";
            if (check.Current == null)
            {
                if (!listen) { state.text = check.Notice; state.color = Amber; }
                detail.text = listen ? (GTM300PtSmoke.Requested ? "테스트 음성 입력" : mic.ActiveMicrophone) : "대기 중";
                result.text = "";
                timing.text = listen ? "흰 선을 넘으면 목소리를 감지해요" : "설정   H";
                return;
            }
            var t = check.Current;
            state.text = !review ? "수어 재생 중" : t.played ? (t.Exact ? "자막과 수어가 일치해요" : "수어 일치   자막 확인 필요") :
                !t.selected ? "수어 선택이 달라요" : "수어 재생이 끝나지 않았어요";
            if (review && !(t.played && t.Exact)) state.color = Amber;
            detail.text = t.Exact ? "인식한 자막" : $"인식한 자막    글자 차이 {t.errors}개";
            result.text = check.Heard;
            timing.text = $"자막 {Seconds(t.captionMs)}    이후 첫 수어 {Seconds(t.firstMs)}";
            secondary.text = "다시 읽기   Backspace";
        }

        internal void Dispose()
        {
            Object.Destroy(overlay);
            foreach (var m in materials) Object.Destroy(m);
        }
    }
}
