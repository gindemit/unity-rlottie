#ifndef _LOTTIE_PLUGIN_H_
#define _LOTTIE_PLUGIN_H_

#include "ExportApi.h"
#include <stdio.h>
#include <stdlib.h>
#include <future>
#include <rlottie.h>

// --- Unity PluginAPI integration -------------------------------------------
// If we build with the official Unity PluginAPI headers, include them here so
// UNITY_INTERFACE_API is defined BEFORE we typedef UnityRenderingEvent.
#if !defined(__EMSCRIPTEN__)
#   include "IUnityInterface.h"
#endif

// Provide portable fallbacks when PluginAPI headers are not available.
#if !defined(UNITY_INTERFACE_API)
#   if defined(_MSC_VER)
#       define UNITY_INTERFACE_API __stdcall
#   else
#       define UNITY_INTERFACE_API
#   endif
#endif

#if !defined(UNITY_INTERFACE_EXPORT)
#   if defined(_MSC_VER)
#       define UNITY_INTERFACE_EXPORT __declspec(dllexport)
#   else
#       define UNITY_INTERFACE_EXPORT __attribute__((visibility("default")))
#   endif
#endif
// --------------------------------------------------------------------------

// Log level enum matching industry standards
typedef enum {
    LOTTIE_LOG_NONE = 0,
    LOTTIE_LOG_ERROR = 1,
    LOTTIE_LOG_WARNING = 2,
    LOTTIE_LOG_INFO = 3
} LottieLogLevel;

typedef enum {
    LOTTIE_COLOR_PROPERTY_FILL = 0,
    LOTTIE_COLOR_PROPERTY_STROKE = 1
} LottieColorProperty;

typedef struct lottie_color_override {
    const char* key_path;
    LottieColorProperty property;
    float red;
    float green;
    float blue;
} lottie_color_override;

typedef struct lottie_animation_wrapper {
    lottie_animation_wrapper *self;
    std::unique_ptr<rlottie::Animation> animation;
    double frameRate;
    int64_t totalFrame;
    double duration;
    int64_t width;
    int64_t height;
    LottieLogLevel logLevel;
} lottie_animation_wrapper;

typedef struct lottie_render_data {
    uint32_t *buffer;
    uint32_t width;
    uint32_t height;
    uint32_t bytesPerLine;
#if !defined(__EMSCRIPTEN__)
    std::future<rlottie::Surface> render_future;
    // Owner of the outstanding request, including external-buffer futures.
    lottie_animation_wrapper* render_pool_owner = nullptr;
    int render_pool_slot = -1;
    uint32_t* external_buffer = nullptr;
    uint32_t external_bytes_per_line = 0;
    bool render_skipped = false;
    void* render_pool_state = nullptr;
#endif
    uint32_t frame_number = 0;
} lottie_render_data;

extern "C" {
    EXPORT_API int32_t lottie_load_from_data(
        const char* json_data,
        const char* resource_path,
        lottie_animation_wrapper** animation_wrapper);
    EXPORT_API int32_t lottie_load_from_file(
        const char *file_path,
        lottie_animation_wrapper **animation_wrapper);
    EXPORT_API int32_t lottie_dispose_wrapper(lottie_animation_wrapper **animation_wrapper);
    EXPORT_API int32_t lottie_render_immediately(
        lottie_animation_wrapper* animation_wrapper,
        lottie_render_data* render_data,
        uint32_t frame_number,
        bool keep_aspect_ratio,
        bool convert_bgra_to_rgba);

    EXPORT_API int32_t lottie_render_create_future_async(
        lottie_animation_wrapper* animation_wrapper,
        lottie_render_data* render_data,
        uint32_t frame_number,
        bool keep_aspect_ratio,
        bool convert_bgra_to_rgba);
    EXPORT_API int32_t lottie_render_try_get_future_result(
        lottie_animation_wrapper* animation_wrapper,
        lottie_render_data* render_data,
        int32_t* ready);
    EXPORT_API int32_t lottie_render_get_future_result(
        lottie_animation_wrapper* animation_wrapper,
        lottie_render_data* render_data);

    EXPORT_API int32_t lottie_allocate_render_data(lottie_render_data** render_data);
    EXPORT_API int32_t lottie_dispose_render_data(lottie_render_data** render_data);
    // Returns whether an upload is still pending. The snapshot records the
    // latest successful submission: sequence in the high word, frame in the low word.
    EXPORT_API int32_t lottie_get_frame_upload_status(
        lottie_animation_wrapper* animation, uint64_t* snapshot);
    
    EXPORT_API int32_t lottie_set_log_level(
        lottie_animation_wrapper* animation_wrapper,
        LottieLogLevel log_level);
    
    EXPORT_API int32_t lottie_set_global_log_level(LottieLogLevel log_level);

    EXPORT_API int32_t lottie_set_fill_color(
        lottie_animation_wrapper* animation_wrapper,
        const char* key_path,
        float red,
        float green,
        float blue);
    EXPORT_API int32_t lottie_set_stroke_color(
        lottie_animation_wrapper* animation_wrapper,
        const char* key_path,
        float red,
        float green,
        float blue);
    EXPORT_API int32_t lottie_apply_color_overrides(
        lottie_animation_wrapper* animation_wrapper,
        const lottie_color_override* overrides,
        uint32_t override_count);

    // Match Unity's expected render-event callback signature. Now that
    // UNITY_INTERFACE_API is guaranteed to be defined, this typedef parses cleanly
    // on all compilers (MSVC/Clang/GCC/ObjC++).
    typedef void (UNITY_INTERFACE_API *UnityRenderingEvent)(int eventID);

    EXPORT_API void* lottie_create_texture(lottie_animation_wrapper* animation, int width, int height);
    EXPORT_API void* lottie_create_texture_with_color_space(
        lottie_animation_wrapper* animation,
        int width,
        int height,
        bool prefer_srgb_sampling);
    EXPORT_API void  lottie_destroy_texture(lottie_animation_wrapper* animation, void* tex);
    EXPORT_API void* lottie_get_native_texture_ptr(lottie_animation_wrapper* animation);
    EXPORT_API void  lottie_update_texture(lottie_animation_wrapper* animation);
    EXPORT_API int32_t lottie_is_native_vulkan_backend_compiled(void);
    EXPORT_API int32_t lottie_supports_native_vulkan_upload(void);
    EXPORT_API int32_t lottie_register_unity_vulkan_texture(
        lottie_animation_wrapper* animation,
        void* native_texture,
        int width,
        int height);
    EXPORT_API int32_t lottie_is_vulkan_upload_available(lottie_animation_wrapper* animation);
    EXPORT_API int32_t lottie_register_unity_opengl_texture(
        lottie_animation_wrapper* animation,
        void* native_texture,
        int width,
        int height);
    EXPORT_API int32_t lottie_is_opengl_upload_available(lottie_animation_wrapper* animation);
    EXPORT_API UnityRenderingEvent lottie_get_render_event_func(void);
#if !defined(__EMSCRIPTEN__)
    // Advisory queue snapshot, not a reservation. Later arrivals remain queued
    // for the next pump frame; render-thread dequeue/lifetime checks still apply.
    EXPORT_API int32_t lottie_get_pending_upload_count(void);
#endif
#if defined(__EMSCRIPTEN__)
#if defined(LOTTIE_WEBGL_NATIVE_STATE_TRACE)
    // v1 caller-owned, little-endian primitive ABI. Never export native pointers.
    struct LottieWebGLTraceHeader
    {
        uint32_t magic, abiVersion, headerBytes, recordBytes, capacity;
        uint32_t storedRecords, returnedRecords, callbacksDropped, registrationsRejected;
        uint32_t callbacksTotal, registrationsTotal, requestsTotal, requestsRejected, eventsIssuedTotal;
        uint32_t preArmStateDetected, lateArmTotal, unmatchedEventsTotal, identityOverflowTotal, flags;
        uint32_t armUnityFrame, firstSequence, lastSequence;
        uint32_t registrationMetadataLossTotal, requestMetadataLossTotal;
        uint32_t reserved0, reserved1, reserved2, reserved3, reserved4, reserved5, reserved6, reserved7;
    };
    struct LottieWebGLTraceRecord
    {
        uint32_t recordBytes, abiVersion, sequence, registrationUnityFrame, outcome, validFlags, reservedB, animationId;
        uint32_t generation, registrationAttempt, registrationOrigin, requestSequence, requestUnityFrame;
        uint32_t eventToken, eventUnityFrame, callbackSequence;
        uint32_t textureToken, width, height, pendingBefore, pendingAfter, availableBefore, availableAfter, contextStatus;
        uint32_t contextMajor, contextMinor, contextLost, isTextureResult, previousTextureRelation;
        uint32_t previousUnpackAlignment, pixelUnpackBufferBound, unpackRowLength, unpackSkipRows, unpackSkipPixels;
        uint32_t reservedC, reservedD, checkedUploadError, checkedUploadErrorValid, restorationCompleted, firstDrainedError;
        uint32_t drainedErrorCount, reserved0, reserved1, reserved2, reserved3, reserved4, reserved5, reserved6;
    };
    EXPORT_API int32_t lottie_webgl_trace_arm(uint32_t abi, uint32_t header_bytes,
        uint32_t record_bytes, uint32_t arm_unity_frame);
    EXPORT_API int32_t lottie_webgl_trace_register(lottie_animation_wrapper* animation,
        void* native_texture, int32_t width, int32_t height, uint32_t animation_id,
        uint32_t generation, uint32_t texture_token, uint32_t registration_attempt,
        uint32_t unity_frame, uint32_t origin);
    EXPORT_API int32_t lottie_webgl_trace_request(lottie_animation_wrapper* animation,
        lottie_render_data* render_data, uint32_t animation_id, uint32_t generation,
        uint32_t request_sequence, uint32_t unity_frame);
    EXPORT_API int32_t lottie_webgl_trace_issue(uint32_t event_token, uint32_t unity_frame);
    EXPORT_API int32_t lottie_webgl_trace_copy(uint32_t abi, uint32_t header_bytes,
        uint32_t record_bytes, void* header, uint32_t header_capacity_bytes,
        void* records, uint32_t record_capacity, uint32_t record_capacity_bytes);
#endif
    EXPORT_API void lottie_register_webgl_rendering_plugin(void);
    EXPORT_API int32_t lottie_register_unity_webgl_texture(
        lottie_animation_wrapper* animation,
        void* native_texture,
        int width,
        int height);
    EXPORT_API void lottie_unregister_unity_webgl_texture(lottie_animation_wrapper* animation);
    EXPORT_API int32_t lottie_request_webgl_texture_upload(
        lottie_animation_wrapper* animation,
        lottie_render_data* render_data);
    // Advisory count of pending WebGL states; never consumes uploads.
    EXPORT_API int32_t lottie_get_webgl_pending_upload_count(void);
    EXPORT_API int32_t lottie_is_webgl_upload_available(lottie_animation_wrapper* animation);
    EXPORT_API UnityRenderingEvent lottie_get_webgl_render_event_func(void);
#endif
}

#endif // !_LOTTIE_PLUGIN_H_
