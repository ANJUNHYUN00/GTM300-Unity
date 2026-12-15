// Local, single-client whisper.cpp worker. No sockets, microphone or audio files.
// Binary stdin: int32 frame count, threads, audio context, beam width, UTF-8 hint byte count,
// then the hint bytes and mono float32 PCM. A request carries its own vocabulary.
// Binary stdout: version handshake, then int32 byte count and UTF-8 per request.
// The only command allowed during inference is a zero frame count (cancel).
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <string.h>
#include "whisper.h"

static HANDLE input, output;
static float pcm[16000 * 32];
static char transcript[65536];

static bool read_all(void *data, DWORD size) {
    DWORD got;
    while (size) {
        if (!ReadFile(input, data, size, &got, NULL) || !got) return false;
        data = (char *)data + got;
        size -= got;
    }
    return true;
}

static bool write_all(const void *data, DWORD size) {
    DWORD sent;
    while (size) {
        if (!WriteFile(output, data, size, &sent, NULL) || !sent) return false;
        data = (const char *)data + sent;
        size -= sent;
    }
    return true;
}

static bool interrupted(void *unused) {
    (void)unused;
    DWORD waiting = 0;
    return !PeekNamedPipe(input, NULL, 0, NULL, &waiting, NULL) || waiting > 0;
}

static void quiet(enum ggml_log_level level, const char *text, void *unused) {
    (void)level; (void)text; (void)unused;
}

#define IMPORT(lib, fn) \
    __typeof__(&fn) call_##fn = (__typeof__(&fn))GetProcAddress(lib, #fn); \
    if (!call_##fn) return 3

int main(void) {
    input = GetStdHandle(STD_INPUT_HANDLE);
    output = GetStdHandle(STD_OUTPUT_HANDLE);
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
    HMODULE whisper = LoadLibraryW(L"whisper.dll");
    HMODULE ggml = GetModuleHandleW(L"ggml.dll");
    if (!whisper || !ggml) return 2;
    IMPORT(whisper, whisper_version);
    // Structs passed by value must match the headers used at build time.
    if (strcmp(call_whisper_version(), "1.9.6")) return 4;
    IMPORT(ggml, ggml_backend_load_all_from_path);
    IMPORT(whisper, whisper_log_set);
    IMPORT(whisper, whisper_context_default_params);
    IMPORT(whisper, whisper_init_from_file_with_params);
    IMPORT(whisper, whisper_full_default_params);
    IMPORT(whisper, whisper_full);
    IMPORT(whisper, whisper_full_n_segments);
    IMPORT(whisper, whisper_full_get_segment_text);
    IMPORT(whisper, whisper_free);

    call_whisper_log_set(quiet, NULL);
    call_ggml_backend_load_all_from_path(".");
    struct whisper_context_params init = call_whisper_context_default_params();
    init.use_gpu = false;
    init.flash_attn = true;
    struct whisper_context *ctx = call_whisper_init_from_file_with_params("../ggml-base.bin", init);
    if (!ctx) return 5;
    const int32_t ready = 0x47544D02;
    if (!write_all(&ready, 4)) return 6;
    int32_t n;
    while (read_all(&n, 4)) {
        if (n == 0) continue;
        int32_t threads, audio_ctx, beam, bytes_hint;
        char hint[1024];
        if (n < 0 || n > (int)(sizeof pcm / sizeof pcm[0]) ||
            !read_all(&threads, 4) || !read_all(&audio_ctx, 4) || !read_all(&beam, 4) ||
            threads < 1 || threads > 16 || audio_ctx < 128 || audio_ctx > 1500 ||
            beam < 1 || beam > 5 || !read_all(&bytes_hint, 4) ||
            bytes_hint < 0 || bytes_hint >= (int)sizeof hint ||
            !read_all(hint, bytes_hint) || !read_all(pcm, n * sizeof(float))) break;
        hint[bytes_hint] = 0;
        struct whisper_full_params p = call_whisper_full_default_params(
            beam > 1 ? WHISPER_SAMPLING_BEAM_SEARCH : WHISPER_SAMPLING_GREEDY);
        p.language = "ko";
        p.initial_prompt = hint;
        p.no_context = true;
        p.n_threads = threads;
        p.audio_ctx = audio_ctx;
        p.greedy.best_of = beam;
        p.beam_search.beam_size = beam;
        p.temperature_inc = 0;
        p.print_realtime = p.print_progress = p.print_timestamps = false;
        p.abort_callback = interrupted;
        int status = call_whisper_full(ctx, p, pcm, n);
        int32_t bytes = 0;
        if (!interrupted(NULL)) {
            if (status != 0) bytes = -1;
            else {
                int segments = call_whisper_full_n_segments(ctx);
                for (int i = 0; i < segments; i++) {
                    const char *s = call_whisper_full_get_segment_text(ctx, i);
                    size_t len = strlen(s);
                    if (bytes + len + 1 >= sizeof transcript) { bytes = -1; break; }
                    if (bytes > 0 && s[0] != ' ') transcript[bytes++] = ' ';
                    memcpy(transcript + bytes, s, len);
                    bytes += (int32_t)len;
                }
            }
        }
        if (!write_all(&bytes, 4) || (bytes > 0 && !write_all(transcript, bytes))) break;
    }
    call_whisper_free(ctx);
    return 0;
}
