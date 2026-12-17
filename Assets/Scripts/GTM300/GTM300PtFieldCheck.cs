using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Panacea.GTM300
{
    // Operator-only check. The guide observes the ordinary microphone and player.
    // The reference phrase is never submitted to the recognizer or the HUD.
    public sealed class GTM300PtFieldCheck : MonoBehaviour
    {
        internal enum Phase { Waiting, Listen, Playing, Review, Summary }
        internal sealed class Trial
        {
            internal int number, errors, characters, completed;
            internal bool study, selected, played, skipped;
            internal GTM300SignVideoPlayer.Tempo tempo;
            internal float captionMs = -1, firstMs = -1;
            internal bool Exact => !skipped && errors == 0;
        }

        internal readonly List<Trial> Results = new List<Trial>();
        internal static int[] Order => GTM300PtLexicon.DemoOrder;
        internal Phase State { get; private set; }
        internal Trial Current { get; private set; }
        internal string Heard { get; private set; }
        internal string Notice { get; private set; }
        internal string SavedPath { get; private set; }
        internal bool Visible { get; private set; }
        private int revision = -1;
        internal int Index => revision < 0 ? Results.Count : revision;
        internal int Number => Order[Index];
        internal string Target => GTM300PtLexicon.Phrases[Number-1];
        internal GTM300OfflineWhisperStt Mic { get; private set; }
        internal bool ExternalDisplay => output != null && output.OutputDisplay > 0;
        private GTM300ImuSceneController output;
        private GTM300GlassHud hud;
        private GTM300SignVideoPlayer player;
        private GTM300KoreanKeywordExtractor extractor;
        private GTM300PtLexicon vocabulary;
        private GTM300PtFieldView view;
        private GTM300KeywordResult spoken;
        private readonly List<string> started = new List<string>(3);
        private GTM300KoreanSpeechCaption speech;
        private GTM300RuntimeTuner tuner;
        private float readyAt, captionAt;
        private bool openOnLaunch;

        private void Awake()
        {
            hud = GetComponent<GTM300GlassHud>();
            player = hud != null ? hud.Player : null;
            speech = GetComponent<GTM300KoreanSpeechCaption>();
            Mic = speech.offlineWhisper;
            tuner = GetComponent<GTM300RuntimeTuner>();
            extractor = GetComponent<GTM300KoreanKeywordExtractor>();
            output = GetComponent<GTM300ImuSceneController>();
            openOnLaunch = Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtCheck") >= 0;
            if (player == null || extractor == null || Mic == null) enabled = false;
        }

        internal void Open()
        {
            if (!isActiveAndEnabled || Visible) return;
            openOnLaunch = false;
            tuner.showPanel = false;
            hud.DismissWelcome();
            if (view == null) view = new GTM300PtFieldView();
            if (vocabulary == null) vocabulary = new GTM300PtLexicon(Application.streamingAssetsPath);
            view.SetVisible(true);
            Visible = true;
            Mic.Transcribed += Receive;
            player.OnSign += Observe;
            player.SignCompleted += Completed;
            if (State != Phase.Summary) WaitForQuiet();
        }

        internal void Close()
        {
            openOnLaunch = false;
            if (!Visible) return;
            Visible = false;
            Mic.Transcribed -= Receive;
            player.OnSign -= Observe;
            player.SignCompleted -= Completed;
            view.SetVisible(false);
            Heard = null;
            spoken = null;
        }

        private void OnDisable() => Close();
        private void OnDestroy() => view?.Dispose();

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9))
            {
                if (Visible) Close(); else Open();
                return;
            }
            if (openOnLaunch && !hud.ShowingWelcome) Open();
            if (!Visible) return;
            if (Input.GetKeyDown(KeyCode.Escape) || view.CloseClicked) { Close(); return; }
            if (Input.GetKeyDown(KeyCode.Backspace) || (State == Phase.Summary && view.RecheckClicked)) Retry();
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || view.PrimaryClicked)
                Advance();
            else if (view.SecondaryClicked || (State == Phase.Summary && Input.GetKeyDown(KeyCode.E)) ||
                     (State == Phase.Listen && Input.GetKeyDown(KeyCode.N)))
            {
                if (State == Phase.Summary && SavedPath != null)
                    Application.OpenURL(new Uri(Path.GetDirectoryName(SavedPath)).AbsoluteUri);
                else if (State == Phase.Summary) Export();
                else if (State == Phase.Review) Retry();
                else Skip();
            }
        }

        private void WaitForQuiet()
        {
            State = Phase.Waiting;
            Heard = Notice = null;
            spoken = null;
            Current = null;
            started.Clear();
        }

        private string Blocker()
        {
            if (!Mic.IsRecording || !Mic.automaticListening) return "H 키로 마이크를 확인하세요";
            if (!player.isActiveAndEnabled) return "H 키로 아바타를 켜 주세요";
            if (!speech.captionText.isActiveAndEnabled) return "H 키로 자막을 켜 주세요";
            if (tuner.IsKeywordCaptionMode) return "K 키로 전체 문장을 켜 주세요";
            return null;
        }

        private void LateUpdate()
        {
            if (!Visible) return;
            if (State == Phase.Playing && !player.Busy)
            {
                Current.played = Current.selected &&
                    Current.completed == spoken.Motions.Length &&
                    started.SequenceEqual(spoken.Motions.Select(c => c.WordId));
                State = Phase.Review;
            }
            if (State == Phase.Listen && (Blocker() != null || player.Busy)) WaitForQuiet();
            if (State == Phase.Waiting)
            {
                Notice = Blocker();
                if (Notice == null && (player.Busy || !Mic.CanChangeVocabulary)) Notice = "앞 문장이 끝날 때까지 기다려 주세요";
                if (Notice == null)
                {
                    readyAt = Time.realtimeSinceStartup;
                    State = Phase.Listen;
                }
            }
            view.Refresh(this, tuner.AvatarOnLeft);
        }

        private void Receive(string text, float ended)
        {
            if (State != Phase.Listen || ended < readyAt) return;
            captionAt = Time.realtimeSinceStartup;
            Heard = GTM300TextUtil.Caption(text);
            spoken = extractor.LastResult;
            var expected = vocabulary.Match(Target);
            string target = GTM300PtLexicon.Compact(Target);
            Current = new Trial {
                number = Number, study = Mic.StudyVocabulary, characters = target.Length,
                tempo = player.Pace,
                errors = GTM300PtLexicon.Distance(target, GTM300PtLexicon.Compact(Heard)),
                captionMs = (captionAt-ended)*1000,
                selected = spoken != null && spoken.SourceText == Heard && expected != null &&
                    expected.Motions.Select(c => c.WordId).SequenceEqual(spoken.Motions.Select(c => c.WordId))
            };
            State = Phase.Playing;
        }

        private void Observe(string id)
        {
            if (id == null || State != Phase.Playing || player.CurrentResult != spoken) return;
            if (started.Count == 0) Current.firstMs = (Time.realtimeSinceStartup-captionAt)*1000;
            started.Add(id);
        }

        private void Completed(GTM300KeywordResult result)
        {
            if (State == Phase.Playing && result == spoken) Current.completed++;
        }

        internal void Retry()
        {
            if (State == Phase.Review) WaitForQuiet();
            else if (State == Phase.Summary)
            {
                revision = Results.FindIndex(t => !t.Exact || !t.played);
                if (revision >= 0) WaitForQuiet();
            }
        }

        internal void Skip()
        {
            if (State != Phase.Listen || !Mic.CanChangeVocabulary) return;
            Current = new Trial { number = Number, skipped = true, study = Mic.StudyVocabulary };
            State = Phase.Review;
            Advance();
        }

        internal void Advance()
        {
            if (State == Phase.Summary)
            {
                Results.Clear();
                SavedPath = null;
                WaitForQuiet();
                return;
            }
            if (State != Phase.Review) return;
            if (revision < 0) Results.Add(Current);
            else
            {
                // A second pass visits each missed prompt once. Skipping keeps
                // the original measurement, and a new export never overwrites it.
                if (!Current.skipped)
                {
                    Results[revision] = Current;
                    SavedPath = null;
                }
                revision = Results.FindIndex(revision+1, t => !t.Exact || !t.played);
            }
            WaitForQuiet();
            if (Index == Order.Length) State = Phase.Summary;
        }

        // Opt-in local metrics only. Neither the raw transcript, device names
        // nor any microphone data belong in the exported file.
        internal void Export()
        {
            if (State != Phase.Summary || SavedPath != null) return;
            try
            {
                var dir = GTM300PtSmoke.Requested ? Path.Combine(Application.dataPath, "..", "PTChecks")
                                                  : Path.Combine(Application.persistentDataPath, "FieldChecks");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "PT-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".csv");
                using (var file = new StreamWriter(new FileStream(path, FileMode.CreateNew), new UTF8Encoding(true)))
                {
                    file.WriteLine("phrase,study,skipped,characters,errors,sign_match,playback_match,completed,end_to_caption_ms,caption_to_sign_ms,sign_tempo");
                    foreach (var t in Results)
                        file.WriteLine($"{t.number},{t.study},{t.skipped},{t.characters},{t.errors},{t.selected},{t.played},{t.completed},{Ms(t.captionMs)},{Ms(t.firstMs)},{(t.skipped ? "" : t.tempo.ToString())}");
                }
                SavedPath = path;
                Notice = "결과 저장 완료";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            { Notice = "저장 실패   폴더 권한을 확인하세요"; }
        }

        private static string Ms(float ms) => ms < 0 ? "" : Mathf.RoundToInt(ms).ToString();
    }
}
