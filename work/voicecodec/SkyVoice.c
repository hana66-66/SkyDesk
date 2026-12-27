/* Decode the supplied clip without temporary files. No playback rate or
   channel conversion is applied here. Both clients use the same PCM data. */
#define MA_NO_DEVICE_IO
#define MA_NO_THREADING
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_ENGINE
#define MA_NO_NODE_GRAPH
#define MA_NO_GENERATION
#define MA_NO_ENCODING
#define MA_NO_WAV
#define MA_NO_MP3
#define STB_VORBIS_HEADER_ONLY
#include "stb_vorbis.c"
#define MINIAUDIO_IMPLEMENTATION
#include "miniaudio.h"
#undef STB_VORBIS_HEADER_ONLY
#include "stb_vorbis.c"

__declspec(dllexport) int sky_decode(const unsigned char *data, int size, short *pcm,
                                   int maxSamples, int *sampleRate, int *channels)
{
    ma_decoder d;
    ma_uint32 ch, hz;
    ma_uint64 got = 0, extra = 0;
    ma_decoder_config cfg = ma_decoder_config_init(ma_format_s16, 0, 0);
    int samples = 0;
    if (!data || !pcm || !channels || !sampleRate || size < 32 || size > 8388608 || maxSamples < 2) return 0;
    if (!memcmp(data, "fLaC", 4)) cfg.encodingFormat = ma_encoding_format_flac;
    else if (!memcmp(data, "OggS", 4)) cfg.encodingFormat = ma_encoding_format_vorbis;
    else return 0;
    if (ma_decoder_init_memory(data, (size_t)size, &cfg, &d) != MA_SUCCESS) return 0;
    if (ma_decoder_get_data_format(&d, NULL, &ch, &hz, NULL, 0) == MA_SUCCESS &&
        (ch == 1 || ch == 2) && hz >= 8000 && hz <= 96000) {
        ma_uint64 limit = maxSamples / ch;
        ma_result status = ma_decoder_read_pcm_frames(&d, pcm, limit, &got);
        if (status == MA_SUCCESS || status == MA_AT_END) {
            if (got == limit) {
                short tail[2];
                ma_decoder_read_pcm_frames(&d, tail, 1, &extra);
            }
            if (got && !extra) {
                *channels = (int)ch;
                *sampleRate = (int)hz;
                samples = (int)(got * ch);
            }
        }
    }
    ma_decoder_uninit(&d);
    return samples;
}
