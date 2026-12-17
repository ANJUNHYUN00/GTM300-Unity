using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Panacea.GTM300
{
    // The microphone keeps writing into a circular clip while a worker decodes the previous utterance.
    public class GTM300OfflineWhisperStt : MonoBehaviour
    {
        [Header("Offline Whisper")]
        [Tooltip("비우면 글래스 마이크를 우선 사용하고 없으면 Windows 기본 입력으로 전환합니다.")]
        public string microphoneDevice = "";
        [Range(8000, 48000)] public int sampleRate = 16000;
        [Range(3f, 30f)] public float maxRecordingSeconds = 15f;
        [Range(1, 12)] public int cpuThreads = 6;
        [Header("Automatic Listening")]
        public bool automaticListening = true;
        public bool startAutomatically = true;
        public bool adaptToRoom = true;
        [Range(0.005f, 0.10f)] public float voiceThreshold = 0.015f;
        [Range(0.4f, 2.5f)] public float trailingSilenceSeconds = 1.02f;
        [Header("Live Partial Captions")]
        public bool enableLivePartialCaptions = true;
        [Range(0.8f, 3f)] public float partialCaptionIntervalSeconds = 1.2f;
        [Range(0.5f, 3f)] public float partialMinimumAudioSeconds = 1f;
        public GTM300KoreanSpeechCaption speechCaption;

        public bool IsRecording => clip != null;
        public string ActiveMicrophone => IsRecording ? device ?? "Windows 기본 입력" : "";
        public float InputLevel { get; private set; }
        public float DetectionThreshold => adaptToRoom && IsRecording ? gate.Threshold : voiceThreshold;
        public bool RoomLevelReady => adaptToRoom && IsRecording && gate.Calibrated;
        public bool IsTranscribing => worker != null && !preview;
        internal bool SpeechUnderway => IsRecording && automaticListening && first >= 0 && voiceFrames >= rate*.08f;
        internal bool HasPendingAudio => worker != null || finals.Count > 0;
        // Raised after the live result has passed through the keyword router.
        // Example buttons and partial captions never produce a measurement.
        internal event Action<string, float> Transcribed;
        public bool IsContinuousMode => automaticListening;
        // Scope the ambiguous equipment word to the scripted exercise. Never
        // replace a decoded foot instruction or infer a sign from the demo order.
        private const string GeneralTerms = "헬스 PT. 바벨, 플랭크, 무게, 핀, 자세, 발뒤꿈치, 무릎, 팔꿈치, 날개뼈, 어깨, 으쓱, 호흡, 무리.";
        private const string StudyTerms = "PT 운동. 바벨, 바를, 플랭크, 세트, 무게, 의자, 한 칸, 핀, 핀을 꽂다, 무리, 무리하지, 호흡, 엉덩이, 일직선, 어지러우세요, 올라올.";
        internal bool StudyVocabulary { get; set; }
        internal bool CanChangeVocabulary => !HasPendingAudio && (!IsRecording || (automaticListening && first < 0));
        public bool IsReady => File.Exists(CliPath) && File.Exists(ModelPath) &&
                               new FileInfo(ModelPath).Length > 140000000;
        public string StatusMessage { get; private set; }
        private string Root => Path.Combine(Application.streamingAssetsPath, "GTM300Whisper");
        private string CliPath => Path.Combine(Root, "Release", "whisper-cli.exe");
        private string ModelPath => Path.Combine(Root, "ggml-base.bin");

        private AudioClip clip;
        private readonly GTM300VoiceGate gate = new GTM300VoiceGate();
        private const float DecodeAfter = .16f, SplitAfter = .44f, ConfirmAfter = .46f;
        private string device;
        private float[] block;
        private int rate, channels, step, cursor, voiceFrames;
        private long total, first, last, nextPreview, boundary;
        private float lastUpdate;
        private readonly Queue<(float[] pcm,int rate,int channels,float ended)> finals = new Queue<(float[],int,int,float)>();
        private float voiceEndedAt, decodingEnd;
        private Task<string> worker;
        private GTM300WhisperSession session;
        private CancellationTokenSource stop;
        private bool preview;
        private bool tentativeShown, completePhrase;
        private long tentativeEnd = -1;
        private long resumedAt = -1;
        private int voiceBeforePause;

        private void Awake()
        {
            StudyVocabulary = Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtStudy") >= 0;
            if (speechCaption == null) speechCaption = GetComponent<GTM300KoreanSpeechCaption>();
            RefreshStatus();
        }

        private IEnumerator Start()
        {
            yield return null;
            if (GTM300PtSmoke.Requested) WarmUp();
            if (!GTM300PtSmoke.Requested && startAutomatically && automaticListening && speechCaption != null &&
                speechCaption.useOfflineWhisper) BeginCapture();
        }

        private void WarmUp()
        {
            if (session != null || Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmWhisperCli") >= 0) return;
            string path = Path.Combine(Root, "Release", "gtm-whisper.exe");
            if (File.Exists(path)) session = new GTM300WhisperSession(path);
        }

        public void RefreshStatus() => StatusMessage = IsReady ? "오프라인 Whisper 준비됨" : "Whisper 실행 파일 또는 모델이 없습니다.";

        public bool BeginCapture()
        {
            if (IsRecording || GTM300PtSmoke.Requested) return false;
            RefreshStatus();
            if (!IsReady) { speechCaption?.ReportOfflineError(StatusMessage); return false; }
            try
            {
                speechCaption?.FindPreferredMicrophone();
                device = string.IsNullOrWhiteSpace(microphoneDevice) ? speechCaption?.PreferredMicrophoneDevice : microphoneDevice;
                var available = speechCaption != null ? speechCaption.InputDevices : Microphone.devices;
                if (available.Length == 0) throw new InvalidOperationException("마이크를 연결한 뒤 H 키로 입력을 선택해 주세요.");
                if (!string.IsNullOrEmpty(device) && Array.IndexOf(available, device) < 0)
                    throw new InvalidOperationException("선택한 마이크가 없습니다. H 키로 입력을 다시 선택해 주세요.");
                if (string.IsNullOrEmpty(device))
                {
                    if (speechCaption != null && speechCaption.requireGlassesMicrophone)
                        throw new InvalidOperationException("글래스 마이크를 연결해 주세요.");
                    device = null;
                }
                clip = Microphone.Start(device, true, Mathf.CeilToInt(maxRecordingSeconds) + 2, sampleRate);
                if (clip == null) throw new InvalidOperationException("마이크를 시작할 수 없습니다.");
                WarmUp();
                InitializeBuffer();
                StatusMessage = "듣는 중";
                speechCaption?.ReportOfflineListening(StatusMessage);
                return true;
            }
            catch (Exception e)
            {
                ReleaseMic();
                speechCaption?.ReportOfflineError(e.Message);
                return false;
            }
        }

        private void InitializeBuffer()
        {
            rate = clip.frequency;
            channels = clip.channels;
            step = rate / 50;
            block = new float[step*channels];
            total = boundary = cursor = 0;
            lastUpdate = Time.realtimeSinceStartup;
            gate.Reset(voiceThreshold);
            ResetSegment();
        }

        private void Update()
        {
            FinishWorker();
            if (!IsRecording || GTM300PtSmoke.Requested) return;
            int position;
            try { position = Microphone.GetPosition(device); }
            catch (ArgumentException) { InputLost(); return; }
            catch (UnityException) { InputLost(); return; }
            if (position < 0 || Time.realtimeSinceStartup - lastUpdate > 3)
            {
                InputLost();
                return;
            }
            ProcessFrames((position - cursor + clip.samples) % clip.samples);
        }

        private void ProcessFrames(int available, bool streaming = true)
        {
            float capturedAt = Time.realtimeSinceStartup;
            if (available >= step) lastUpdate = capturedAt;
            while (available >= step)
            {
                // A cancelled mid-word preview can still own the worker when speech
                // resumes. Preserve this pause in the ring until its own endpoint
                // can be decoded. Yield to Update, never block the microphone or HUD.
                // Keep enough headroom for the segment and its pre-roll on wrap.
                if (streaming && automaticListening && first >= 0 && voiceFrames >= rate*.08f &&
                    total-last >= rate*SplitAfter && total-first+available < clip.samples-rate/2)
                {
                    if (worker == null)
                    {
                        Submit(true);
                        tentativeEnd = last;
                    }
                    if (!preview || tentativeEnd != last || stop.IsCancellationRequested) return;
                }
                if (!clip.GetData(block, cursor)) { InputLost(); return; }
                cursor = (cursor + step) % clip.samples;
                available -= step;
                total += step;
                double sum = 0;
                foreach (float value in block) sum += value*value;
                // Each block is 20 ms. Fast attack and a short decay leave quiet
                // syllables visible on the operator's microphone meter.
                float rms = (float)Math.Sqrt(sum / block.Length);
                InputLevel = Mathf.Max(rms, InputLevel * .86f);
                if (!automaticListening)
                {
                    if (total >= rate*maxRecordingSeconds) { EndCapture(); return; }
                    continue;
                }
                bool backgroundOnly = false;
                bool voiced = adaptToRoom
                    ? gate.Observe(rms, voiceThreshold, out backgroundOnly, block, rate, channels)
                    : rms >= voiceThreshold;
                if (backgroundOnly && first >= 0 && total-first <= rate*.26f)
                {
                    ResetSegment();
                    continue;
                }
                if (voiced)
                {
                    long onset = total-step - (adaptToRoom ? gate.LeadBlocks*step : 0);
                    // Speech can resume while a possible ending is still decoding. Remember
                    // exactly where it resumed so the new frames don't get dropped or replayed.
                    if (preview && worker != null && tentativeEnd == last && tentativeEnd >= 0)
                    {
                        if (onset-last >= rate*SplitAfter)
                        {
                            resumedAt = onset;
                            voiceBeforePause = voiceFrames;
                        }
                        else CancelPreview(); // Still the same word or clause.
                    }
                    if (first < 0)
                    {
                        first = onset;
                        nextPreview = first + (int)(rate*partialMinimumAudioSeconds);
                    }
                    last = total;
                    // Exclude unread audio, even when Update drains several
                    // 20 ms blocks or a stalled decoder left a capture backlog.
                    voiceEndedAt = capturedAt - available/(float)rate;
                    voiceFrames += step;
                }
                if (first < 0) continue;
                // Give the complete audio priority over a partial that stopped mid-word.
                if (total-last >= rate*DecodeAfter && voiceFrames >= rate*.08f)
                {
                    if (worker == null)
                    {
                        Submit(true);
                        tentativeEnd = last;
                    }
                    else if (preview && tentativeEnd != last && resumedAt < 0 && !stop.IsCancellationRequested)
                        CancelPreview();
                }
                if (total-last >= rate*trailingSilenceSeconds || total-first >= rate*maxRecordingSeconds)
                {
                    bool silent = total-last >= rate*trailingSilenceSeconds;
                    if (voiceFrames >= rate*.08f) Submit(false);
                    ResetSegment();
                    if (silent) boundary = total-rate/4;
                }
            }
            if (enableLivePartialCaptions && automaticListening && first >= 0 && total >= nextPreview &&
                total-last < rate*DecodeAfter && voiceFrames >= rate*.12f && worker == null)
            {
                nextPreview = total + (int)(partialCaptionIntervalSeconds*rate);
                Submit(true);
            }
        }

        private void ResetSegment()
        {
            gate.EndPhrase();
            tentativeEnd = resumedAt = -1;
            first = -1;
            voiceFrames = 0;
            boundary = total;
        }

        public void EndCapture()
        {
            if (!IsRecording) return;
            if (automaticListening ? first >= 0 && voiceFrames >= rate*.08f : total >= rate/4) Submit(false);
            else
            {
                CancelPreview();
                speechCaption?.RestoreFinal();
            }
            ReleaseMic();
        }

        private void InputLost()
        {
            ReleaseMic();
            DiscardPending();
            speechCaption?.ReportOfflineError("마이크 연결이 끊겼습니다. H 키로 입력을 다시 선택해 주세요.");
        }

        private void ReleaseMic()
        {
            InputLevel = 0;
            if (clip == null) return;
            if (!GTM300PtSmoke.Requested)
            {
                try { Microphone.End(device); }
                catch (ArgumentException) { Debug.LogWarning("[GTM300-STT] 입력 장치가 제거됐습니다."); }
                catch (UnityException e) { Debug.LogWarning("[GTM300-STT] " + e.Message); }
            }
            Destroy(clip);
            clip = null;
        }

        private void Submit(bool partial)
        {
            if (!partial && worker != null && preview && tentativeEnd >= 0 && tentativeEnd == last &&
                !stop.IsCancellationRequested)
            {
                preview = false;
                speechCaption?.ReportOfflineTranscribing("인식 중…");
                return;
            }
            long start = automaticListening ? Math.Max(boundary, first-rate/4) : 0;
            long end = automaticListening ? Math.Min(total, last+rate/4) : total;
            var pcm = new float[(int)(end-start)*channels];
            if (!clip.GetData(pcm, (int)(start % clip.samples))) return;
            // Speculate before a full 250 ms tail exists. Preserve the decoder's
            // padding without reading future samples from the microphone ring.
            if (partial && total-last >= rate*DecodeAfter && end < last+rate/4)
                Array.Resize(ref pcm, (int)(last+rate/4-start)*channels);
            float ended = automaticListening ? voiceEndedAt : Time.realtimeSinceStartup;
            if (partial) StartWorker(pcm, rate, channels, ended, true, total-last < rate*DecodeAfter);
            else
            {
                CancelPreview();
                // Bound backlog when the target machine is overloaded, preserving the newest speech.
                if (finals.Count == 3) { finals.Dequeue(); Debug.LogWarning("[GTM300-STT] 처리 대기 초과"); }
                finals.Enqueue((pcm, rate, channels, ended));
                speechCaption?.ReportOfflineTranscribing("인식 중…");
                StartNext();
            }
        }

        private void StartNext()
        {
            if (worker != null || finals.Count == 0) return;
            var item = finals.Dequeue();
            StartWorker(item.pcm, item.rate, item.channels, item.ended, false);
        }

        private void StartWorker(float[] pcm, int hz, int count, float ended, bool partial, bool draft = false)
        {
            decodingEnd = ended;
            tentativeEnd = resumedAt = -1;
            tentativeShown = completePhrase = false;
            preview = partial;
            stop = new CancellationTokenSource();
            string cli = CliPath, model = ModelPath;
            var cancel = stop.Token;
            int threads = Mathf.Clamp(cpuThreads, 1, Math.Max(1, Environment.ProcessorCount-1));
            var decoder = session;
            string terms = StudyVocabulary ? StudyTerms : GeneralTerms;
            bool checkTone = !draft && automaticListening && adaptToRoom && gate.Calibrated && gate.Background >= .004f;
            worker = Task.Run(() => Decode(decoder, cli, model, threads, pcm, hz, count, draft, checkTone, terms, cancel), cancel);
        }

        private void FinishWorker()
        {
            if (worker == null || !worker.IsCompleted) return;
            if (preview && tentativeEnd >= 0 && (tentativeEnd == last || resumedAt >= 0) && !stop.IsCancellationRequested &&
                !worker.IsFaulted && !worker.IsCanceled)
            {
                if (!tentativeShown)
                {
                    completePhrase = GTM300PtLexicon.HasSentenceBoundary(worker.Result);
                    // Avoid matching a draft and opening a provisional video when
                    // this very update will already publish the final transcript.
                    bool confirming = completePhrase && (resumedAt >= 0 || total-last >= rate*ConfirmAfter);
                    if (!confirming && enableLivePartialCaptions && !string.IsNullOrWhiteSpace(worker.Result))
                    {
                        speechCaption?.ReportOfflinePartial(worker.Result);
                        // A pause already produced a fresh caption. Avoid a duplicate
                        // decode as soon as the next syllable arrives.
                        nextPreview = Math.Max(nextPreview, tentativeEnd + (long)(rate*partialCaptionIntervalSeconds));
                    }
                    tentativeShown = true;
                }
                // Unknown or incomplete phrases keep the longer silence window. No text
                // is generated from the reference phrases and partials never trigger signs.
                if (resumedAt >= 0)
                {
                    if (completePhrase)
                    {
                        preview = false;
                        // Short pauses may share silence on both sides. Never
                        // include samples from the preceding voiced block.
                        boundary = tentativeEnd;
                        first = resumedAt;
                        voiceFrames -= voiceBeforePause;
                        nextPreview = first + (int)(rate*partialMinimumAudioSeconds);
                    }
                    tentativeEnd = resumedAt = -1;
                }
                else
                {
                    if (!completePhrase || total-last < rate*ConfirmAfter) return;
                    preview = false;
                    ResetSegment();
                    boundary = last;
                }
            }
            var task = worker;
            worker = null;
            bool discard = stop.IsCancellationRequested || task.IsCanceled;
            stop.Dispose();
            stop = null;
            if (task.IsFaulted)
            {
                var error = task.Exception.GetBaseException();
                if (!discard && !preview)
                {
                    Debug.LogWarning("[GTM300-WHISPER] " + error.Message);
                    speechCaption?.ReportOfflineError("음성을 변환할 수 없습니다.");
                }
            }
            else if (!discard)
            {
                string text = task.Result;
                if (preview)
                {
                    if (enableLivePartialCaptions && !tentativeShown) speechCaption?.ReportOfflinePartial(text);
                }
                else if (!string.IsNullOrWhiteSpace(text))
                {
                    float ended = decodingEnd;
                    speechCaption?.PublishOfflineResult(text);
                    Transcribed?.Invoke(text, ended);
                }
                else speechCaption?.RestoreFinal();
            }
            StartNext();
        }

        private void CancelPreview()
        {
            if (preview) stop?.Cancel();
        }

        public void DiscardPending()
        {
            stop?.Cancel();
            finals.Clear();
            ResetSegment();
        }

        private void OnDisable()
        {
            ReleaseMic();
            DiscardPending();
            session?.Dispose();
            session = null;
        }

        internal void BeginReplay(AudioClip stream)
        {
            if (!GTM300PtSmoke.Requested || IsRecording || HasPendingAudio) throw new InvalidOperationException();
            clip = stream;
            InitializeBuffer();
        }

        internal void FeedReplay(int endFrame)
        {
            if (!GTM300PtSmoke.Requested || !IsRecording || endFrame > clip.samples) throw new InvalidOperationException();
            ProcessFrames(endFrame - (int)total);
        }

        internal void TestAudio(AudioClip sample)
        {
            if (!GTM300PtSmoke.Requested || worker != null) return;
            var pcm = new float[sample.samples*sample.channels];
            if (!sample.GetData(pcm, 0)) return;
            // Exercise 20 ms segmentation and ring wrap without opening a microphone.
            clip = AudioClip.Create("Test ring", sample.samples+sample.frequency*3, sample.channels, sample.frequency, false);
            InitializeBuffer();
            cursor = clip.samples-rate;
            total = cursor;
            boundary = total;
            if (clip.SetData(pcm, cursor+rate/2))
                ProcessFrames(sample.samples+rate*2, streaming: false);
            ReleaseMic();
        }

        // Unity calls stay on the main thread. Both decoders receive the same mono audio.
        private static string Decode(GTM300WhisperSession decoder, string cli, string model, int threads, float[] pcm, int hz,
                                     int count, bool draft, bool checkTone, string terms, CancellationToken cancel)
        {
            const int target = 16000;
            int frames = pcm.Length/count;
            int length = Math.Max(target, (int)((long)frames*target/hz));
            // Only mid-speech previews can take the cheaper path. All endpoints,
            // including those promoted from previews, use the full search.
            int context = Math.Min(1500, Math.Max(draft ? 384 : 512, length/320 + 100));
            int beam = draft ? 1 : 2;
            float[] mono = pcm;
            if (count != 1 || hz != target || frames != length)
            {
                mono = new float[length];
                for (int i = 0; i < length; i++)
                {
                    int pos = (int)((long)i*hz/target);
                    if (pos >= frames) break;
                    float x = 0;
                    for (int c = 0; c < count; c++) x += pcm[pos*count+c];
                    mono[i] = x/count;
                }
            }
            cancel.ThrowIfCancellationRequested();
            if (checkTone) GTM300VoiceGate.ReduceSteadyTone(mono);
            // Use one bounded gain for the whole utterance. Never amplify the
            // input used for room calibration, the level meter or segmentation.
            float peak = 0;
            foreach (var x in mono) peak = Math.Max(peak, Math.Abs(x));
            if (peak > 0 && peak < .15f)
            {
                float gain = Math.Min(24f, .6f/peak);
                for (int i = 0; i < mono.Length; i++) mono[i] *= gain;
            }
            string decoded = decoder?.Decode(mono, threads, context, beam, terms, cancel);
            cancel.ThrowIfCancellationRequested();
            if (decoded != null) return decoded;
            // A missing helper or a mismatched DLL can still use the standalone CLI.
            byte[] wav;
            using (var buffer = new MemoryStream(44 + length*2))
            using (var writer = new BinaryWriter(buffer))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36+2*length);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(target);
                writer.Write(target*2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(length*2);
                foreach (float value in mono)
                    writer.Write((short)Math.Max(-32768, Math.Min(32767, Math.Round(value*32768))));
                wav = buffer.ToArray();
            }

            var start = new ProcessStartInfo
            {
                FileName = cli,
                Arguments = $"-m \"{model}\" -f - -of memory -l ko -t {threads} -nt -np -bs {beam} -bo {beam} -nf -ac {context} --prompt \"{terms}\"",
                WorkingDirectory = Path.GetDirectoryName(cli),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            cancel.ThrowIfCancellationRequested();
            using (var proc = Process.Start(start))
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            using (timeout.Token.Register(() =>
            {
                try { if (!proc.HasExited) proc.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }))
            {
                timeout.CancelAfter(20000);
                var output = proc.StandardOutput.ReadToEndAsync();
                var errors = proc.StandardError.ReadToEndAsync();
                using (var input = proc.StandardInput.BaseStream) input.Write(wav, 0, wav.Length);
                proc.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                if (timeout.IsCancellationRequested) throw new TimeoutException();
                if (proc.ExitCode != 0) throw new InvalidOperationException("Whisper exit " + proc.ExitCode);
                string raw = output.GetAwaiter().GetResult();
                string error = errors.GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(raw) && error.Contains("error:")) throw new InvalidDataException("Whisper input");
                return string.Join(" ", raw.Trim().Split(new[] {'\r','\n'}, StringSplitOptions.RemoveEmptyEntries)).Trim();
            }
        }
    }
}
