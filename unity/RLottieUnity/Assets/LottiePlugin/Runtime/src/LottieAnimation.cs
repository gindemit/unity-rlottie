using LottiePlugin.Support;
using LottiePlugin.Utility;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace LottiePlugin
{
    public enum LottieTextureUploadBackend
    {
        ManagedTextureUpload,
        NativeVulkan,
        NativeExternalTexture,
        WebGLManagedTextureUpload,
        WebGLShaderConversion,
        NativeOpenGL,
        NativeWebGL
    }

    public sealed class LottieAnimationOptions
    {
        internal const uint DefaultComponentTextureSize = 128;
        internal static uint ComponentTextureSize(uint size) => size == 0 ? DefaultComponentTextureSize : size;
        public int TargetFps { get; set; } = 30;
        public int ResolutionDivider { get; set; } = 1;
        public bool PauseIfCulled { get; set; } = true;
        public Func<bool> VisibilityEvaluator { get; set; }
        public LottieLogLevel LogLevel { get; set; } = LottieLogLevel.Warning;
        public bool UseManagedTextureUpload { get; set; }
        internal bool RequireTexture2D { get; set; }
        public IReadOnlyList<LottieColorOverride> ColorOverrides { get; set; }
    }

    public sealed partial class LottieAnimation : IDisposable
    {
        private static readonly HashSet<LottieAnimation> sAlive = new HashSet<LottieAnimation>();
        private static readonly object sAliveLock = new object();

        public event Action<LottieAnimation> Started;
        public event Action<LottieAnimation> Paused;
        public event Action<LottieAnimation> Stopped;
        /// <summary>Raised after Started when playback continues from a pause.</summary>
        public event Action<LottieAnimation> Resumed;
        /// <summary>Raised once when non-looping playback reaches its end.</summary>
        public event Action<LottieAnimation> Completed;
        /// <summary>Reports how many loop boundaries were crossed in a playback update.</summary>
        public event Action<LottieAnimation, int> LoopCompleted;
        /// <summary>Reports a marker and how many times playback crossed its start frame.</summary>
        public event Action<LottieAnimation, LottieMarker, int> MarkerReached;
        /// <summary>Reports the frame submitted to the output texture. Native results arrive on a later Unity tick and may coalesce.</summary>
        public event Action<LottieAnimation, int> FramePresented;
        internal event Action<Texture, Texture> OutputTextureReplaced;

        public Texture2D Texture { get; private set; }
        
        /// <summary>
        /// Gets the output texture for rendering. On WebGL with shader conversion mode,
        /// this returns the RenderTexture after BGRA to RGBA conversion.
        /// On other platforms or with native conversion, this returns the same as Texture.
        /// </summary>
        public Texture OutputTexture
        {
            get
            {
                return GetOutputTexture();
            }
        }
        
        public int CurrentFrame { get; private set; }
        internal bool AsyncDrawPending => _asyncDrawWasCalled;
        public double FrameRate => _animationWrapper.frameRate;
        public long TotalFramesCount => _animationWrapper.totalFrames;
        public double DurationSeconds => _animationWrapper.duration;
        public LottieMarkerSet Markers { get; private set; }
        public bool IsPlaying { get; private set; }
        public bool Loop { get; set; } = true;
        internal bool HoldLastFrameOnCompletion { get; set; } = true;
        internal bool PlaybackEnded => _restartOnPlay && !IsPlaying;
        public LottieTextureUploadBackend TextureUploadBackend { get; private set; }
        public int TargetFps
        {
            get => _targetFps;
            set
            {
                int clamped = Mathf.Max(1, value);
                if (_targetFps != clamped)
                {
                    _targetFps = clamped;
                    UpdateFrameDelta();
                }
            }
        }
        public int ResolutionDivider => _resolutionDivider;
        public bool PauseIfCulled { get; set; }
        public Func<bool> VisibilityEvaluator
        {
            get => _visibilityEvaluator;
            set => _visibilityEvaluator = value;
        }
        public LottieLogLevel LogLevel
        {
            get => _logLevel;
            set
            {
                if (_logLevel != value)
                {
                    _logLevel = value;
                    if (_animationWrapperIntPtr != IntPtr.Zero)
                    {
                        NativeBridge.LottieSetLogLevel(_animationWrapperIntPtr, _logLevel);
                    }
                }
            }
        }

        private IntPtr _animationWrapperIntPtr;
        private LottieAnimationWrapper _animationWrapper;

        private IntPtr _lottieRenderDataIntPtr;
        private LottieRenderData _lottieRenderData;
        private NativeArray<byte> _pixelData;
        private bool _ownsPixelData;
        private bool _usesCPURendering;
        private bool _usesUnityOwnedNativeTexture;
        private bool _usesUnityOwnedOpenGLTexture;
        private bool _usesUnityOwnedWebGLTexture;
        private bool _useManagedTextureUpload;
        private bool _vulkanReregisterAttempted;
        private bool _openGLReregisterAttempted;
        private bool _webGLReregisterAttempted;
        private ulong _uploadSnapshotAtRetry;
        private static bool sVulkanNativeUploadLogged;
        private static bool sVulkanFallbackLogged;
        private static bool sOpenGLNativeUploadLogged;
        private static bool sOpenGLFallbackLogged;
        private static bool sWebGLNativeUploadLogged;
        private static bool sWebGLFallbackLogged;
        private float _timeSinceLastRenderCall;
        private double _frameDelta;
        private double _clipFrameDelta;
        private int _targetFps;
        private int _resolutionDivider = 1;
        private Func<bool> _visibilityEvaluator;
        private bool _asyncDrawWasCalled;
        private int _asyncFrame;
        private ulong _lastNativeFrameUpload;
        private bool _disposed;
        private LottieLogLevel _logLevel = LottieLogLevel.Warning;

        private LottieMarker[] _playbackMarkers;
        private bool _paused;
        private bool _restartOnPlay;
        private int _playbackRevision;

        private IntPtr _nativeTexturePtr;

#if UNITY_WEBGL && !UNITY_EDITOR
        // WebGL shader-based BGRA to RGBA conversion
        private static Material s_BGRAtoRGBAMaterial;
        private static Shader s_BGRAtoRGBAShader;
        private Texture2D _sourceTexture; // Source texture in BGRA format
        private RenderTexture _convertedRT; // Render texture after shader conversion
        private bool _useShaderConversion;
#endif

        static LottieAnimation()
        {
            // Also apply the default to existing native libraries, which may
            // have been built with a more verbose global log level.
            NativeBridge.LottieSetGlobalLogLevel(LottieLogLevel.Warning);
            Application.quitting += DisposeAll;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += DisposeAll;
#endif
        }

        private LottieAnimation(string jsonData, string resourcesPath, uint width, uint height, LottieAnimationOptions options)
        {
            ThrowIf.String.IsNullOrEmpty(jsonData, nameof(jsonData));
            ThrowIf.Value.IsZero(width, nameof(width));
            ThrowIf.Value.IsZero(height, nameof(height));
            try
            {
                var source = new LottieMarkerSet.ValidatedSource(jsonData);
                string preparedJson = LottieImageAssets.PrepareLocal(jsonData, source.ImageSlots, resourcesPath);
                _animationWrapper = NativeBridge.LoadFromData(preparedJson, string.Empty, out _animationWrapperIntPtr);
                Markers = source.MapFrames(_animationWrapper.totalFrames, () => _disposed);
                CompleteConstruction(width, height, options);
            }
            catch
            {
                Dispose(false);
                throw;
            }
        }
        private void CompleteConstruction(uint width, uint height, LottieAnimationOptions options)
        {
            options = options ?? new LottieAnimationOptions();
            _clipFrameDelta = _animationWrapper.duration / _animationWrapper.totalFrames;
            InitializeOptions(options);
            if (options.ColorOverrides != null)
                ApplyColorOverrides(options.ColorOverrides);
            uint scaledWidth = ApplyResolutionDivider(width, _resolutionDivider);
            uint scaledHeight = ApplyResolutionDivider(height, _resolutionDivider);
            CreateRenderDataTexture2DMarshalToNative(scaledWidth, scaledHeight, options.RequireTexture2D);
            IsPlaying = true;
            _playbackMarkers = Markers.Markers.OrderBy(marker => marker.FirstRenderFrame).ToArray();
            RegisterAliveInstance();
        }

        private void InitializeOptions(LottieAnimationOptions options)
        {
            options = options ?? new LottieAnimationOptions();
            _resolutionDivider = Mathf.Max(1, options.ResolutionDivider);
            _targetFps = Mathf.Max(1, options.TargetFps);
            PauseIfCulled = options.PauseIfCulled;
            _visibilityEvaluator = options.VisibilityEvaluator;
            _logLevel = options.LogLevel;
            _useManagedTextureUpload = options.UseManagedTextureUpload;
            if (_animationWrapperIntPtr != IntPtr.Zero)
            {
                NativeBridge.LottieSetLogLevel(_animationWrapperIntPtr, _logLevel);
            }
            UpdateFrameDelta();
        }

        private void UpdateFrameDelta()
        {
            double targetDelta = 1.0 / _targetFps;
            _frameDelta = Math.Max(_clipFrameDelta, targetDelta);
        }

        private static uint ApplyResolutionDivider(uint value, int divider)
        {
            if (divider <= 1)
            {
                return value;
            }

            uint d = (uint)divider;
            return ((value - 1u) / d) + 1u;
        }
        ~LottieAnimation()
        {
            Dispose(false);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        private void Dispose(bool disposing)
        {
            if (_disposed)
                return;
            _disposed = true;

            if (disposing)
            {
                Started = null;
                Paused = null;
                Stopped = null;
                Resumed = null;
                Completed = null;
                LoopCompleted = null;
                MarkerReached = null;
                FramePresented = null;
                LottieUploadPump.ForgetFrameUpload(this);
                OutputTextureReplaced = null;
            }

            lock (sAliveLock)
            {
                sAlive.Remove(this);
            }

            PlatformDisposeAsyncDraw();
            PlatformDisposeNativeTexture();
            if (_lottieRenderDataIntPtr != IntPtr.Zero)
            {
                NativeBridge.LottieDisposeRenderData(ref _lottieRenderDataIntPtr);
                _lottieRenderDataIntPtr = IntPtr.Zero;
            }
            _lottieRenderData = default;
            PlatformDisposePixelData();
            _pixelData = default;
            _ownsPixelData = false;
            PlatformDisposeWebGLTextures();
            if (Texture != null)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(Texture);
                else
                    UnityEngine.Object.DestroyImmediate(Texture);
                Texture = null;
            }
            if (_animationWrapperIntPtr != IntPtr.Zero)
            {
                NativeBridge.Dispose(ref _animationWrapperIntPtr);
                _animationWrapperIntPtr = IntPtr.Zero;
            }
            _animationWrapper = default;
            _asyncDrawWasCalled = false;
        }
        public void Update(float animationSpeed = 1f)
        {
            UpdateInternal(animationSpeed, false);
        }
        public void UpdateAsync(float animationSpeed = 1f)
        {
            AdvanceAsync(animationSpeed);
        }

        internal bool AdvanceAsync(float animationSpeed)
        {
            bool wrapped = UpdateInternal(animationSpeed, true);
            if (!_disposed)
                DrawOneFrameAsyncGetResult();
            return wrapped;
        }
        public void TogglePlay()
        {
            if (IsPlaying)
                Pause();
            else
                Play();
        }
        public void Play()
        {
            bool resumed = _paused;
            int revision = ++_playbackRevision;
            _paused = false;
            IsPlaying = true;
            int frame = _restartOnPlay ? 0 : CurrentFrame;
            _restartOnPlay = false;
            DrawOneFrame(frame);
            if (!IsCurrentPlayback(revision))
                return;
            Started?.Invoke(this);
            if (!IsCurrentPlayback(revision))
                return;
            if (resumed)
                Resumed?.Invoke(this);
            else
                NotifyMarkers(frame - 1, frame, 0, revision);
        }
        public void Pause()
        {
            ++_playbackRevision;
            _paused |= IsPlaying;
            IsPlaying = false;
            Paused?.Invoke(this);
        }
        public void Stop()
        {
            StopPlayback(null);
        }
        internal void StopPlayback(int? displayFrame)
        {
            int revision = ++_playbackRevision;
            IsPlaying = false;
            _paused = false;
            _restartOnPlay = displayFrame.HasValue;
            _timeSinceLastRenderCall = 0f;
            if (_asyncDrawWasCalled)
                PlatformDisposeAsyncDraw();
            CurrentFrame = 0;
            if (displayFrame.HasValue)
                DrawOneFrame(displayFrame.Value);
            if (IsCurrentPlayback(revision))
                Stopped?.Invoke(this);
        }
        public void DrawOneFrame(int frameNumber)
        {
            if (_asyncDrawWasCalled)
            {
                PlatformDisposeAsyncDraw();
            }
            PlatformDrawOneFrame(frameNumber);
        }

        /// <summary>Overrides every fill resolved by the rlottie keypath.</summary>
        public void SetFillColor(string keyPath, Color color)
        {
            ApplyColorOverrides(new[] { LottieColorOverride.Fill(keyPath, color) });
        }

        /// <summary>Overrides every stroke resolved by the rlottie keypath.</summary>
        public void SetStrokeColor(string keyPath, Color color)
        {
            ApplyColorOverrides(new[] { LottieColorOverride.Stroke(keyPath, color) });
        }

        /// <summary>Applies fill and stroke overrides in one native call.</summary>
        public void ApplyColorOverrides(IReadOnlyList<LottieColorOverride> overrides)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(LottieAnimation));
            if (overrides == null)
                throw new ArgumentNullException(nameof(overrides));
            if (_asyncDrawWasCalled)
                PlatformDisposeAsyncDraw();
            int result = NativeBridge.ApplyColorOverrides(_animationWrapperIntPtr, overrides);
            if (result != 0)
                throw new InvalidOperationException("The native rlottie library could not apply color overrides.");
        }

        public void DrawMarkerFrame(string markerName, float normalized)
        {
            DrawOneFrame(Markers.Frame(markerName, normalized));
        }
        public void DrawOneFrameAsyncPrepare(int frameNumber)
        {
            if (_asyncDrawWasCalled)
            {
                return;
            }

            PlatformDrawOneFrameAsyncPrepare(frameNumber);
            _asyncFrame = frameNumber;
            CurrentFrame = frameNumber;
            _asyncDrawWasCalled = true;
        }
        public void DrawOneFrameAsyncGetResult()
        {
            PlatformDrawOneFrameAsyncGetResult();
        }

        private void ReportFrameUpload(int frame, bool queued)
        {
            if (_disposed)
                return;
#if !(UNITY_WEBGL && !UNITY_EDITOR)
            // WebGL also watches without a listener, to recover a failed upload
            // of an animation that is not drawn again.
            if (FramePresented == null)
                return;
#endif
            if (queued)
            {
                LottieUploadPump.WatchFrameUpload(this);
                return;
            }

            LottieUploadPump.ForgetFrameUpload(this);
            FramePresented?.Invoke(this, frame);
        }

        internal void PollFrameUpload()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (_disposed)
#else
            if (_disposed || FramePresented == null)
#endif
            {
                LottieUploadPump.ForgetFrameUpload(this);
                return;
            }

            bool pending = NativeBridge.LottieGetFrameUploadStatus(_animationWrapperIntPtr, out ulong snapshot) != 0;
            if (!pending)
                LottieUploadPump.ForgetFrameUpload(this);
            if (snapshot != 0 && snapshot != _lastNativeFrameUpload)
            {
                _lastNativeFrameUpload = snapshot;
                try { FramePresented?.Invoke(this, unchecked((int)snapshot)); }
                catch (Exception exception) { Debug.LogException(exception); }
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!pending)
                RecoverFailedWebGLUpload();
#endif
        }

        private unsafe void CreateRenderDataTexture2DMarshalToNative(uint width, uint height, bool requireTexture2D)
        {
            if (_lottieRenderDataIntPtr != IntPtr.Zero)
                return;

            long byteCount = checked((long)width * height * sizeof(uint));
            if (width > int.MaxValue || height > int.MaxValue || byteCount > int.MaxValue ||
                width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize)
                throw new ArgumentOutOfRangeException(nameof(width), "The requested render surface exceeds Unity's supported limits.");

            if (NativeBridge.LottieAllocateRenderData(ref _lottieRenderDataIntPtr) != 0 || _lottieRenderDataIntPtr == IntPtr.Zero)
                throw new InvalidOperationException("The native rlottie render surface could not be allocated.");
            _lottieRenderData = new LottieRenderData
            {
                width = width,
                height = height,
                bytesPerLine = checked(width * sizeof(uint))
            };

            PlatformCreateRenderDataTexture(width, height, requireTexture2D);
            Marshal.StructureToPtr(_lottieRenderData, _lottieRenderDataIntPtr, false);
        }
        private bool IsCurrentPlayback(int revision) => !_disposed && revision == _playbackRevision;

        private bool UpdateInternal(float animationSpeed, bool scheduleAsync)
        {
            bool shouldRender = !PauseIfCulled || _visibilityEvaluator == null || _visibilityEvaluator();
            if (!shouldRender)
            {
                _timeSinceLastRenderCall = 0f;
                return false;
            }

            if (!IsPlaying || _frameDelta <= 0 || TotalFramesCount <= 0)
                return false;

            _timeSinceLastRenderCall += Time.deltaTime * animationSpeed;
            if (!(_timeSinceLastRenderCall >= _frameDelta) || (scheduleAsync && _asyncDrawWasCalled))
                return false;

            int framesDelta = (int)Math.Min(int.MaxValue, Math.Round(_timeSinceLastRenderCall / _frameDelta));
            int previous = CurrentFrame;
            long next = (long)previous + framesDelta;
            int last = (int)TotalFramesCount - 1;
            bool completed = !Loop && next >= last;
            if (scheduleAsync && !completed && !LottieScheduler.TryStartRender())
                return false;

            int revision = _playbackRevision;
            _timeSinceLastRenderCall = 0f;
            if (completed)
            {
                IsPlaying = false;
                _restartOnPlay = true;
                DrawOneFrame(HoldLastFrameOnCompletion ? last : 0);
                NotifyMarkers(previous, last, 0, revision);
                if (IsCurrentPlayback(revision))
                    Completed?.Invoke(this);
                if (IsCurrentPlayback(revision))
                    Stopped?.Invoke(this);
                return false;
            }

            int wraps = (int)(next / TotalFramesCount);
            int frame = (int)(next % TotalFramesCount);
            if (scheduleAsync)
                DrawOneFrameAsyncPrepare(frame);
            else
                DrawOneFrame(frame);
            NotifyMarkers(previous, frame, wraps, revision);
            if (wraps > 0 && IsCurrentPlayback(revision))
                LoopCompleted?.Invoke(this, wraps);
            return wraps > 0;
        }

        private void NotifyMarkers(int previous, int current, int wraps, int revision)
        {
            if (_playbackMarkers.Length == 0 || MarkerReached == null || !IsCurrentPlayback(revision))
                return;

            // Start immediately after the previous frame, then wrap to the
            // beginning of the sorted list. Coalesce repeated crossings.
            int first = 0;
            while (first < _playbackMarkers.Length && _playbackMarkers[first].FirstRenderFrame <= previous)
                ++first;
            for (int i = 0; i < _playbackMarkers.Length && IsCurrentPlayback(revision); ++i)
            {
                LottieMarker marker = _playbackMarkers[(first + i) % _playbackMarkers.Length];
                int frame = marker.FirstRenderFrame;
                int crossings = wraps - (frame <= previous ? 1 : 0) + (frame <= current ? 1 : 0);
                if (crossings > 0)
                    MarkerReached?.Invoke(this, marker, crossings);
            }
        }


        public static LottieAnimation LoadFromJsonFile(string filePath, uint width, uint height, LottieAnimationOptions options = null)
        {
            ThrowIf.String.IsNullOrEmpty(filePath, nameof(filePath));
            ThrowIf.Value.IsZero(width, nameof(width));
            ThrowIf.Value.IsZero(height, nameof(height));
            string json = FilesHelper.ReadAnimationFile(filePath, out string resourcesPath);
            return new LottieAnimation(json, resourcesPath, width, height, options);
        }
        public static LottieAnimation LoadFromJsonData(string jsonData, string resourcesPath, uint width, uint height, LottieAnimationOptions options = null)
        {
            ThrowIf.String.IsNullOrEmpty(jsonData, nameof(jsonData));
            return new LottieAnimation(jsonData, resourcesPath, width, height, options);
        }

        /// <summary>
        /// Sets the native global log level at runtime. This controls messages without
        /// an animation instance; use LogLevel or LottieAnimationOptions.LogLevel
        /// for messages associated with a specific animation.
        /// </summary>
        /// <param name="logLevel">The global log level to set</param>
        public static void SetGlobalLogLevel(LottieLogLevel logLevel)
        {
            NativeBridge.LottieSetGlobalLogLevel(logLevel);
            LottieLogSettings.GlobalLevel = logLevel;
        }

        private void RegisterAliveInstance()
        {
            lock (sAliveLock)
            {
                sAlive.Add(this);
            }
        }

        private static void DisposeAll()
        {
            LottieAnimation[] alive;
            lock (sAliveLock)
            {
                if (sAlive.Count == 0)
                {
                    return;
                }

                alive = new LottieAnimation[sAlive.Count];
                sAlive.CopyTo(alive);
                sAlive.Clear();
            }

            foreach (LottieAnimation animation in alive)
            {
                if (animation == null)
                {
                    continue;
                }

                try
                {
                    animation.Dispose();
                }
                catch
                {
                }
            }
        }
    }
}
