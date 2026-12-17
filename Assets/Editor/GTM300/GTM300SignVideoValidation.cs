using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Panacea.GTM300.EditorTools
{
    public static class GTM300SignVideoValidation
    {
        private static readonly string[] Expected =
        {
            "49", "70 71", "67 55 69", "57 46", "44", "16", "30 40", "", "12 49", "60 61 63",
            "43", "12 70", "", "39", "13 64", "43 70", "", "72", "75 12", "87 73q 74", "76q 47 52", "79 78 59"
        };

        [MenuItem("GTM300/8d. PT 수어 · 22개 발화 검증", false, 76)]
        public static void Validate()
        {
            CheckVoiceGate();
            if (!GTM300PtLexicon.HasSentenceBoundary("멈췄세요. 바를 내려놓으세요.") ||
                !GTM300PtLexicon.HasSentenceBoundary("다시 한번. 플랭크 10초 남았어요. 버티세요!") ||
                !GTM300PtLexicon.HasSentenceBoundary("엄당이가 너무 올라갔어요. 몸을 일직선으로 만드세요.") ||
                GTM300PtLexicon.HasSentenceBoundary("엄당이가 너무 올라갔어요.") ||
                GTM300PtLexicon.HasSentenceBoundary("팔을 천천히 굽힌 다음 양쪽 손을 일직선으로 만드세요.") ||
                GTM300PtLexicon.HasSentenceBoundary("멈췄세요.") ||
                GTM300PtLexicon.HasSentenceBoundary("멈췄세요. 발을 내려놓으세요."))
                throw new Exception("PT onset error boundary");
            var pt = new GTM300PtLexicon(Application.streamingAssetsPath);
            int errors = 0;
            int ready = 0;
            foreach (var item in pt.Items.Where(x => x.HasMotion))
            {
                string path = Path.Combine(pt.Root, item.path);
                if (!File.Exists(path) || new FileInfo(path).Length < 1024)
                {
                    errors++;
                    Debug.LogError("[PT] 누락 " + path);
                }
                else ready++;
            }
            if (!File.Exists(Path.Combine(pt.Root,"SignVideos/PT/idle.png")) || ready < 54) errors++;
            if (GTM300PtLexicon.DemoOrder.Distinct().Count() != 10 ||
                GTM300PtLexicon.DemoOrder.Any(n => n < 1 || n > Expected.Length || !Expected[n-1].Contains(" ")))
                errors++;
            int pairs = 0;
            void Check(string phrase, string expected, bool study)
            {
                var r = pt.Match(phrase);
                string ids = r == null ? "" : string.Join(" ", r.Motions.Select(m => m.WordId));
                Debug.Log($"[PT] {phrase} => {r?.DisplayText} [{ids}]");
                if (ids != expected || (study && (r == null || r.Keywords.Length < 2 || r.Keywords.Length > 3)))
                {
                    Debug.LogError($"[PT] 불일치 {phrase} [{ids}] expected [{expected}]");
                    errors++;
                }
                if (study && r?.Motions.Length >= 2) pairs++;
                if (r == null) return;
                foreach (var cue in r.Motions)
                {
                    if (cue.KeywordIndex < r.Keywords.Length && r.Keywords[cue.KeywordIndex] == cue.Item.label &&
                        cue.Length > 0 && cue.Start >= 0 && cue.Start + cue.Length <= phrase.Length) continue;
                    errors++;
                    Debug.LogError($"[PT] 자막 강조 위치 오류 {phrase} {cue.WordId}");
                }
            }
            void CheckSpans(string phrase, string expected)
            {
                var r = pt.Match(phrase);
                string words = r == null ? "" : string.Join("|", r.Motions.Select(c => phrase.Substring(c.Start, c.Length)));
                if (words == expected) return;
                Debug.LogError($"[PT] 강조 원문 불일치 [{words}] expected [{expected}]");
                errors++;
            }
            for (int i = 0; i < Expected.Length; i++) Check(GTM300PtLexicon.Phrases[i], Expected[i], true);
            foreach (var n in GTM300PtLexicon.DemoOrder)
            {
                var phrase = GTM300PtLexicon.Phrases[n-1];
                int pause = phrase.IndexOfAny(new[] { '.', '!', '?' });
                if (!GTM300PtLexicon.HasSentenceBoundary(phrase) ||
                    (pause > 0 && GTM300PtLexicon.HasSentenceBoundary(phrase.Substring(0, pause+1))))
                {
                    Debug.LogError("[PT] 발화 분리 오류 " + n);
                    errors++;
                }
            }
            Check("멈추지 마세요", "", false);
            Check("안 아파요", "", false);
            Check("앉지 마세요", "", false);
            Check("숨을 참지 마세요", "", false);
            Check("무게를 올리면 안 됩니다", "", false);
            Check("바로 시작해요", "", false);
            Check("어디가 아프세요? 물이 하지 마세요", "87 73q 74", false);
            Check("물이 하지 마세요", "", false);
            Check("안 괜찮아요", "", false);
            Check("어지러오세요. 앉아서 숨 고르세요.", "76q 47 52", false);
            Check("멈추세요. 바벨을 내려 놓으세요.", "75 12", false);
            Check("멈추세요. 발을 내려놓으세요.", "75", false);
            Check("좋아요, 5개 남았어요. 조금만 더! 멈추세요!", "75", false);
            Check("21분", "", false);
            Check("숨을 내쉬세요", "49", false);
            Check("의자를 낮춰주세요", "13", false);
            Check("몸무게가 15kg 늘었습니다", "", false);
            Check("쉬운 동작입니다", "", false);
            Check("바닥을 밀어 주세요", "", false);
            Check("플랭크 십 초 남았어요, 버텨 주세요", "57 46", false);
            Check("천천히 천천히 앉으세요", "70 47", false);
            Check("어디가아프세요?무리하지마세요", "87 73q 74", false);
            Check("무게를 오 킬로 추가할게요", "60 63 61", false);
            CheckSpans(GTM300PtLexicon.Phrases[2], "좋아요|5개 남았어요|조금만 더");
            CheckSpans(GTM300PtLexicon.Phrases[6], "몸을|일직선으로");
            CheckSpans(GTM300PtLexicon.Phrases[9], "무게를|올릴게요|5kg");
            CheckSpans("좋습니다, 다섯 개  남았어요. 좀 더!", "좋습니다|다섯 개  남았어요|좀 더");
            CheckSpans("어디가아프세요?무리하지마세요", "어디가|아프세요|무리하지마세요");
            CheckSpans("어디가 아프세요? 물이 하지 마세요", "어디가|아프세요|물이 하지 마세요");
            CheckSpans("앉지 마세요", "");
            const string dotted = " ㆍ 좋아요 · 5개•남았어요.⋅조금만・더!  ";
            var clean = pt.Match(dotted);
            if (clean == null || clean.SourceText != "좋아요 5개 남았어요. 조금만 더!" ||
                clean.DisplayText != "좋아요  5개 남음  조금 더" || clean.Motions.Length != 3 ||
                clean.SourceText.Substring(clean.Motions[1].Start, clean.Motions[1].Length) != "5개 남았어요" ||
                GTM300TextUtil.Caption("무게 2.5kg‧추가!") != "무게 2.5kg 추가!" ||
                GTM300TextUtil.Caption("ㆍ· • ⋅") != "")
                throw new InvalidDataException("자막 구분 기호 검증 실패");

            var displays = new[] { "Samsung OLED", "Dell", "S27F350" };
            var automatic = Array.Empty<string>();
            var mics = new[] { "USB Audio", "GTM300 Microphone", "Realtek" };
            const string glassesId = @"MONITOR\MS_0001\driver";
            if (!GTM300DeviceSelection.MatchesGlassesMonitor(glassesId, 1920, 1080) ||
                GTM300DeviceSelection.MatchesGlassesMonitor(glassesId, 1280, 720) ||
                GTM300DeviceSelection.MatchesGlassesMonitor(@"MONITOR\MS_00010\driver", 1920, 1080) ||
                GTM300DeviceSelection.MatchesGlassesMonitor(@"MONITOR\SDC4185\driver", 1920, 1080) ||
                GTM300DeviceSelection.MatchesGlassesMonitor(null, 1920, 1080))
                throw new InvalidDataException("글라스 모니터 식별 검증 실패");
            if (GTM300DeviceSelection.ChooseDisplay(displays, automatic) != 0 ||
                GTM300DeviceSelection.ChooseDisplay(new[] { "PC", @"\\.\DISPLAY2" }, automatic) != 0 ||
                GTM300DeviceSelection.ChooseDisplay(new[] { "PC", @"GTM300 \\.\DISPLAY2" }, new[] { "-gtmDisplay", "0" }) != 0 ||
                GTM300DeviceSelection.ChooseDisplay(displays, new[] { "-gtmDisplay", "2" }) != 2 ||
                GTM300DeviceSelection.ChooseDisplay(displays, new[] { "-gtmDisplay", "9" }) != 0 ||
                GTM300DeviceSelection.ChooseDisplay(new[] { "PC", "GTM-300" }, automatic) != 1 ||
                GTM300DeviceSelection.ChooseDisplay(new[] { "PC", "PANACEA", "GTM300" }, automatic) != 0 ||
                GTM300DeviceSelection.ChooseMicrophone(mics, "", new[]{"USB"}) != mics[1] ||
                GTM300DeviceSelection.ChooseMicrophone(mics, "Realtek", new[]{"USB"}) != mics[2] ||
                GTM300DeviceSelection.ChooseMicrophone(new[]{"USB A", "USB B"}, "", new[]{"USB"}) != "")
                throw new InvalidDataException("장치 선택 검증 실패");
            Debug.Log("[PT-DEVICE] monitor=5/5 routing=10/10 punctuation=OK");
            Debug.Log($"[PT] assets={ready}, multi={pairs}, errors={errors}");
            if (errors != 0) throw new InvalidDataException("PT 검증 실패 " + errors);
        }

        private static void CheckVoiceGate()
        {
            var hum = new float[16000];
            for (int i = 0; i < hum.Length-1440; i++)
                hum[i] = .026f*(float)Math.Sin(2*Math.PI*100*i/16000);
            var changed = (float[])hum.Clone();
            for (int i = 12000; i < changed.Length; i++) changed[i] *= -1;
            var original = (float[])changed.Clone();
            hum[6000] += .3f;
            if (!GTM300VoiceGate.ReduceSteadyTone(hum) || Math.Abs(hum[6000]-.3f) > .00001 ||
                hum.Where((v,i) => i != 6000).Any(v => Math.Abs(v) > .00001) ||
                GTM300VoiceGate.ReduceSteadyTone(changed) || !changed.SequenceEqual(original))
                throw new Exception("PT stationary background filter");
            var gate = new GTM300VoiceGate();
            gate.Reset(.015f);
            for (int i = 0; i < 25; ++i)
                if (gate.Observe(.0002f, .015f, out _)) throw new InvalidDataException("무음 감지 오류");
            if (!gate.Calibrated || !gate.Observe(.006f, .015f, out _))
                throw new InvalidDataException("작은 음성 감지 오류");
            for (int i = 0; i < 20; i++) gate.Observe(i%2 == 0 ? .01f : .004f, .015f, out _);
            for (int i = 0; i < 30; i++)
                if (!gate.Observe(.005f, .015f, out _)) throw new InvalidDataException("발화 중 모음 누락");
            gate.Reset(.015f);
            if (gate.Calibrated || gate.Threshold != .015f) throw new InvalidDataException("입력 초기화 오류");
            bool rejected = false;
            for (int i = 0; i < 100; ++i)
            {
                bool active = gate.Observe(i%2 == 0 ? .019f : .021f, .015f, out bool steady);
                rejected |= steady;
                if (i >= 12 && active) throw new InvalidDataException("고정 배경음 감지 오류");
            }
            if (!rejected || !gate.Observe(.07f, .015f, out _))
                throw new InvalidDataException("배경음 중 발화 누락");
            foreach (int rate in new[] { 8000, 16000, 44100, 48000 })
                CheckMicrophoneBlocks(rate, rate > 16000 ? 2 : 1);
            Debug.Log("[PT-VOICE] quiet, reset, steady background and speech OK");
        }

        private static void CheckMicrophoneBlocks(int rate, int channels)
        {
            var gate = new GTM300VoiceGate();
            gate.Reset(.015f);
            var block = new float[rate/50*channels];
            bool Heard()
            {
                double energy = 0;
                foreach (float sample in block) energy += sample*sample;
                float rms = (float)Math.Sqrt(energy/block.Length);
                return gate.Observe(rms, .015f, out _, block, rate, channels);
            }
            var noise = new System.Random(300);
            for (int frame = 0; frame < 140; frame++)
            {
                // Quiet calibration, intermittent loud hiss and isolated clicks.
                double level = frame >= 20 && frame%20 < 10 ? .04 : .0002;
                for (int i = 0; i < block.Length; i++)
                    block[i] = (float)(level*(2*noise.NextDouble()-1));
                if (frame >= 20 && frame%20 == 12) block[block.Length/2] = .8f;
                if (Heard()) throw new InvalidDataException("잡음 감지 오류 " + rate);
            }
            foreach (int hz in new[] { 60, 650 })
            {
                for (int frame = 0; frame < 10; frame++)
                {
                    for (int i = 0; i < block.Length; i++)
                    {
                        double phase = 2*Math.PI*hz*(frame*rate/50+i/channels)/rate;
                        block[i] = (float)(.05*Math.Sin(phase) + .0002*(noise.NextDouble()*2-1));
                    }
                    if (Heard()) throw new InvalidDataException("단일 주파수 잡음 감지 오류 " + rate);
                }
                Array.Clear(block, 0, block.Length);
                for (int frame = 0; frame < 15; frame++) Heard();
            }
            for (int frame = 0; frame < 6; frame++)
            {
                for (int i = 0; i < block.Length; i++)
                {
                    double phase = 2*Math.PI*175*(frame*rate/50+i/channels)/rate;
                    block[i] = (float)(.005*Math.Sin(phase) + .002*Math.Sin(phase*3));
                }
                if (Heard() != (frame > 0)) throw new InvalidDataException("짧은 유성음 감지 오류 " + rate);
            }
            gate.EndPhrase();
            if (Heard()) throw new InvalidDataException("발화 종료 후 감지 상태 유지 " + rate);
        }

        [MenuItem("GTM300/8e. PT Windows 빌드", false, 77)]
        public static void Build()
        {
            Validate();
            var cv = new FileInfo("Assets/Plugins/x86_64/opencv_world341.dll");
            if (!cv.Exists || cv.Length < 1024*1024)
                throw new InvalidDataException("Git LFS로 opencv_world341.dll을 먼저 받아주세요.");
            string root = Path.Combine(Application.streamingAssetsPath, "GTM300Whisper");
            var model = new FileInfo(Path.Combine(root, "ggml-base.bin"));
            if (!File.Exists(Path.Combine(root, "Release", "whisper-cli.exe")) || !model.Exists || model.Length < 140000000)
                throw new InvalidDataException("로컬 Whisper 설치를 확인하세요.");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/Scenes/GTM300_PhotoAvatar.unity" },
                target = BuildTarget.StandaloneWindows64,
                locationPathName = "Build/GTM300_PT/GTM300_PT.exe"
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("PT build failed: " + report.summary.result);
        }
    }
}
