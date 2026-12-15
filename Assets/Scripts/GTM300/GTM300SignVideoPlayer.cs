using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Panacea.GTM300
{
    // The two muted decoders alternate. A new utterance replaces only the pending signs.
    public sealed class GTM300SignVideoPlayer : MonoBehaviour
    {
        [Range(0.75f, 2f)] public float signingSpeed = 1.45f;
        public string CurrentId { get; private set; }
        public int Completed { get; private set; }
        public int Failed { get; private set; }
        public bool Busy => active != null || next != null || pending.Count > 0;
        public event Action<string> OnSign;

        private sealed class Slot
        {
            public VideoPlayer video;
            public GTM300SignManifestItem item;
            public float deadline;
            public bool failed, ended;
        }

        private readonly Queue<GTM300SignManifestItem> pending = new Queue<GTM300SignManifestItem>();
        private Slot a, b, active, next;
        private RawImage surface;
        private Material material;
        private Texture2D idle;
        private bool visible;

        private void Awake()
        {
            var shader = Resources.Load<Shader>("GTM300Avatar");
            if (shader == null) { Debug.LogError("[GTM300-SIGN] Shader missing"); enabled = false; return; }
            material = new Material(shader);
            var go = new GameObject("PT Sign", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(transform, false);
            surface = go.GetComponent<RawImage>();
            surface.material = material;
            surface.raycastTarget = false;
            surface.rectTransform.anchorMin = Vector2.zero;
            surface.rectTransform.anchorMax = Vector2.one;
            surface.rectTransform.offsetMin = surface.rectTransform.offsetMax = Vector2.zero;
            foreach (var image in GetComponentsInChildren<Graphic>(true))
                if (image != surface) image.enabled = false;
            var photo = GetComponent<GTM300PhotoAvatar>();
            if (photo != null) photo.bobAmplitude = 0;
            try
            {
                idle = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!idle.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath,
                    "SignVideos/PT/idle.png")), true)) throw new InvalidDataException("idle.png");
                idle.wrapMode = TextureWrapMode.Clamp;
                material.SetTexture("_Rest", idle);
                surface.texture = idle;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GTM300-SIGN] 대기 이미지 누락 " + e.Message);
                Destroy(idle);
                idle = null;
                surface.enabled = false;
            }
            a = CreateSlot();
            b = CreateSlot();
        }

        private Slot CreateSlot()
        {
            var video = gameObject.AddComponent<VideoPlayer>();
            var slot = new Slot { video = video };
            video.playOnAwake = false;
            video.isLooping = false;
            video.audioOutputMode = VideoAudioOutputMode.None;
            video.source = VideoSource.Url;
            video.renderMode = VideoRenderMode.APIOnly;
            video.waitForFirstFrame = true;
            video.errorReceived += (_, error) =>
            {
                slot.failed = true;
                Debug.LogWarning("[GTM300-SIGN] " + error);
            };
            video.loopPointReached += _ => slot.ended = true;
            return slot;
        }

        public void Submit(GTM300KeywordResult result)
        {
            if (!isActiveAndEnabled) return;
            pending.Clear();
            if (next != null) { next.video.Stop(); next = null; }
            if (result == null || result.Motions.Length == 0) { Clear(); return; }
            if (Array.Exists(result.Motions, x => x.wordId == "75")) Clear();
            foreach (var item in result.Motions)
            {
                if (pending.Count >= GTM300PtLexicon.Limit) break;
                if (!File.Exists(Path.Combine(Application.streamingAssetsPath, item.path)))
                {
                    Debug.LogWarning("[GTM300-SIGN] 누락 " + item.wordId);
                    Failed++;
                    continue;
                }
                pending.Enqueue(item);
            }
            PrepareNext();
        }

        private void PrepareNext()
        {
            if (next != null || pending.Count == 0) return;
            next = active == a ? b : a;
            next.item = pending.Dequeue();
            next.failed = next.ended = false;
            next.deadline = Time.realtimeSinceStartup + 6;
            next.video.url = Path.Combine(Application.streamingAssetsPath, next.item.path);
            next.video.Prepare();
        }

        private void Update()
        {
            if (!Busy) return;
            float now = Time.realtimeSinceStartup;
            if (active != null)
            {
                var v = active.video;
                if (!visible && v.texture != null && v.frame >= 0)
                {
                    surface.texture = v.texture;
                    surface.enabled = visible = true;
                    CurrentId = active.item.wordId;
                    OnSign?.Invoke(CurrentId);
                    Debug.Log("[GTM300-SIGN] start " + CurrentId);
                }
                if (visible && idle != null && v.length > 0)
                {
                    // Only blend the neutral lead-in and return. Keep all moving hands sharp.
                    float edge = (float)Math.Min(v.time, v.length-v.time);
                    material.SetFloat("_Motion", Mathf.SmoothStep(0, 1, edge/.14f));
                }
                if (active.ended || active.failed || now > active.deadline)
                {
                    if (visible && active.ended && !active.failed) Completed++;
                    else { Failed++; Debug.LogWarning("[GTM300-SIGN] 재생 실패 " + active.item.wordId); }
                    ResetSurface();
                    v.Stop();
                    active = null;
                }
            }
            if (next != null && (next.failed || (!next.video.isPrepared && now > next.deadline)))
            {
                Debug.LogWarning("[GTM300-SIGN] 준비 실패 " + next.item.wordId);
                next.video.Stop();
                next = null;
                Failed++;
            }
            if (active == null && next != null && next.video.isPrepared)
            {
                active = next;
                next = null;
                var v = active.video;
                if (v.canSetPlaybackSpeed) v.playbackSpeed = signingSpeed;
                active.deadline = now + Mathf.Max(8, (float)v.length * 1.6f + 2);
                v.Play();
            }
            PrepareNext();
        }

        private void ResetSurface()
        {
            visible = false;
            CurrentId = null;
            if (material != null) material.SetFloat("_Motion", 1);
            if (surface != null) { surface.texture = idle; surface.enabled = idle != null; }
            OnSign?.Invoke(null);
        }

        public void Clear()
        {
            pending.Clear();
            ResetSurface();
            if (active != null && active.video != null) active.video.Stop();
            if (next != null && next.video != null) next.video.Stop();
            active = next = null;
        }

        private void OnDisable() => Clear();
        private void OnDestroy()
        {
            if (idle != null) Destroy(idle);
            if (material != null) Destroy(material);
        }
    }
}
