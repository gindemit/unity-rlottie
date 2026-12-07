using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace LottiePlugin.UI
{
    [RequireComponent(typeof(RawImage))]
    [ExecuteAlways]
    public sealed class AnimatedImage : MonoBehaviour
    {
        [System.Serializable]
        public class AnimationEvent : UnityEvent<AnimatedImage> {}

        [System.Serializable]
        public class IntegerEvent : UnityEvent<int> {}

        [System.Serializable]
        public class MarkerEvent : UnityEvent<string, int> {}

        public AnimationEvent Started = new AnimationEvent();
        public AnimationEvent Paused = new AnimationEvent();
        public AnimationEvent Stopped = new AnimationEvent();
        public AnimationEvent Resumed = new AnimationEvent();
        public AnimationEvent Completed = new AnimationEvent();
        public IntegerEvent LoopCompleted = new IntegerEvent();
        public MarkerEvent MarkerReached = new MarkerEvent();
        public IntegerEvent FramePresented = new IntegerEvent();

        public Transform Transform { get; private set; }
        public RawImage RawImage { get => _rawImage; internal set { _rawImage = value; } }
        public LottieAnimation Animation => _lottieAnimation;
        internal TextAsset AnimationJson => _animationJson;
        internal uint TextureWidth => LottieAnimationOptions.ComponentTextureSize(_textureWidth);
        internal uint TextureHeight => LottieAnimationOptions.ComponentTextureSize(_textureHeight);
        internal LottieAnimation LottieAnimation => _lottieAnimation;
        internal float AnimationSpeed => _animationSpeed;
        internal bool Loop => _loop;
        internal bool StopOnLastFrame => _stopOnLastFrame;

        [SerializeField] private TextAsset _animationJson = null;
        [SerializeField] private string _resourcesPath = string.Empty;
        [SerializeField] private string _jsonFilePath = string.Empty;
        [SerializeField] private RawImage _rawImage = null;
        [SerializeField] private float _animationSpeed = 1f;
        [SerializeField] private uint _textureWidth = LottieAnimationOptions.DefaultComponentTextureSize;
        [SerializeField] private uint _textureHeight = LottieAnimationOptions.DefaultComponentTextureSize;
        [SerializeField] private bool _playOnAwake = true;
        [SerializeField] private bool _loop = true;
        [SerializeField] private bool _stopOnLastFrame = true;
        [SerializeField] private int _targetFps = 30;
        [SerializeField] private int _resolutionDivider = 1;
        [SerializeField] private bool _pauseIfCulled = true;
        [SerializeField] private LottieLogLevel _logLevel = LottieLogLevel.Warning;

        private LottieAnimation _lottieAnimation;
        private Coroutine _renderLottieAnimationCoroutine;
        private WaitForEndOfFrame _waitForEndOfFrame;

        private void Awake()
        {
            Transform = transform;
            _waitForEndOfFrame = new WaitForEndOfFrame();
        }

        private void Start()
        {
#if UNITY_EDITOR
            if (UnityEditor.BuildPipeline.isBuildingPlayer)
            {
                return;
            }
#endif
            if (_animationJson == null && string.IsNullOrEmpty(_jsonFilePath))
            {
                return;
            }
            if (_rawImage == null)
            {
                _rawImage = GetComponent<RawImage>();
            }
            bool needsFirstFrame = _lottieAnimation == null;
            CreateIfNeededAndReturnLottieAnimation();
            if (_playOnAwake && Application.isPlaying)
            {
                Play();
            }
            else if (needsFirstFrame)
            {
                _lottieAnimation.DrawOneFrame(0);
            }
        }
        private void OnDestroy()
        {
            DisposeLottieAnimation();
        }

        private void OnDisable()
        {
            if (_renderLottieAnimationCoroutine != null)
            {
                StopCoroutine(_renderLottieAnimationCoroutine);
                _renderLottieAnimationCoroutine = null;
            }
        }

        public void Play()
        {
            if (_renderLottieAnimationCoroutine != null)
            {
                StopCoroutine(_renderLottieAnimationCoroutine);
            }
            _renderLottieAnimationCoroutine = StartCoroutine(RenderLottieAnimationCoroutine());
            _lottieAnimation.Play();
        }
        public void Pause()
        {
            _lottieAnimation.Pause();
        }
        public void Stop()
        {
            if (_renderLottieAnimationCoroutine != null)
            {
                StopCoroutine(_renderLottieAnimationCoroutine);
                _renderLottieAnimationCoroutine = null;
            }
            int lastFrame = (int)_lottieAnimation.TotalFramesCount - 1;
            _lottieAnimation.StopPlayback(_stopOnLastFrame ? lastFrame : 0);
        }
        public void LoadFromAnimationJson(string jsonData, uint width, uint height, string resourcesPath = "")
        {
            if (string.IsNullOrWhiteSpace(jsonData))
            {
                throw new System.ArgumentException("The json parameter should be not null or empty");
            }
            if (_rawImage == null)
            {
                _rawImage = GetComponent<RawImage>();
            }
            if (_rawImage == null)
            {
                throw new System.InvalidOperationException(
                    "Can not find the RawImage component on the current game object: " + gameObject.name);
            }
            DisposeLottieAnimation();
            _lottieAnimation = LottieAnimation.LoadFromJsonData(
                jsonData,
                resourcesPath,
                width,
                height,
                CreateOptions());
            BindAnimation();
        }

        public void LoadFromAnimationJsonFile(string filePath, uint width, uint height)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new System.ArgumentException("The json parameter should be not null or empty");
            }
            if (_rawImage == null)
            {
                _rawImage = GetComponent<RawImage>();
            }
            if (_rawImage == null)
            {
                throw new System.InvalidOperationException(
                    "Can not find the RawImage component on the current game object: " + gameObject.name);
            }
            DisposeLottieAnimation();
            _lottieAnimation = LottieAnimation.LoadFromJsonFile(
                filePath,
                width,
                height,
                CreateOptions());
            BindAnimation();
        }

        internal LottieAnimation CreateIfNeededAndReturnLottieAnimation()
        {
            if (_animationJson == null && string.IsNullOrEmpty(_jsonFilePath))
            {
                return null;
            }
            if (_rawImage == null)
            {
                _rawImage = GetComponent<RawImage>();
            }
            if (_rawImage == null)
            {
                return null;
            }
            if (_lottieAnimation == null)
            {
                if (_animationJson != null)
                {
                    _lottieAnimation = LottieAnimation.LoadFromJsonData(
                        _animationJson.text,
                        _resourcesPath ?? string.Empty,
                        TextureWidth,
                        TextureHeight,
                        CreateOptions());
                }
                else if (!string.IsNullOrEmpty(_jsonFilePath))
                {
                    _lottieAnimation = LottieAnimation.LoadFromJsonFile(
                        _jsonFilePath,
                        TextureWidth,
                        TextureHeight,
                        CreateOptions());
                }
                BindAnimation();
            }
            return _lottieAnimation;
        }

        private void BindAnimation()
        {
            ApplyPlaybackOptions(_lottieAnimation);
            _rawImage.texture = _lottieAnimation.OutputTexture;
            _lottieAnimation.OutputTextureReplaced += ReplaceBoundTexture;
            _lottieAnimation.Started += OnAnimationStarted;
            _lottieAnimation.Paused += OnAnimationPaused;
            _lottieAnimation.Stopped += OnAnimationStopped;
            _lottieAnimation.Resumed += OnAnimationResumed;
            _lottieAnimation.Completed += OnAnimationCompleted;
            _lottieAnimation.LoopCompleted += OnLoopCompleted;
            _lottieAnimation.MarkerReached += OnMarkerReached;
            _lottieAnimation.FramePresented += OnFramePresented;
        }

        private void ApplyPlaybackOptions(LottieAnimation animation)
        {
            animation.Loop = _loop;
            animation.HoldLastFrameOnCompletion = _stopOnLastFrame;
        }

        private void ReplaceBoundTexture(Texture previous, Texture replacement)
        {
            if (_rawImage != null && _rawImage.texture == previous)
                _rawImage.texture = replacement;
        }

        internal void DisposeLottieAnimation()
        {
            if (_lottieAnimation != null)
            {
                _lottieAnimation.OutputTextureReplaced -= ReplaceBoundTexture;
                ReplaceBoundTexture(_lottieAnimation.OutputTexture, null);
                _lottieAnimation.Started -= OnAnimationStarted;
                _lottieAnimation.Paused -= OnAnimationPaused;
                _lottieAnimation.Stopped -= OnAnimationStopped;
                _lottieAnimation.Resumed -= OnAnimationResumed;
                _lottieAnimation.Completed -= OnAnimationCompleted;
                _lottieAnimation.LoopCompleted -= OnLoopCompleted;
                _lottieAnimation.MarkerReached -= OnMarkerReached;
                _lottieAnimation.FramePresented -= OnFramePresented;
                _lottieAnimation.Dispose();
                _lottieAnimation = null;
            }
        }

        private IEnumerator RenderLottieAnimationCoroutine()
        {
            while (true)
            {
                yield return _waitForEndOfFrame;
                if (_lottieAnimation != null)
                {
                    var animation = _lottieAnimation;
                    ApplyPlaybackOptions(animation);
                    animation.UpdateAsync(_animationSpeed);
                    if (animation == _lottieAnimation && animation.PlaybackEnded)
                        yield break;
                }
            }
        }

        private void OnAnimationStarted(LottieAnimation animation)
        {
            Started.Invoke(this);
        }

        private LottieAnimationOptions CreateOptions()
        {
            return new LottieAnimationOptions
            {
                TargetFps = Mathf.Max(1, _targetFps),
                ResolutionDivider = Mathf.Max(1, _resolutionDivider),
                PauseIfCulled = _pauseIfCulled,
                LogLevel = _logLevel,
                // Inspector previews run without the play-mode upload pump.
                UseManagedTextureUpload = !Application.isPlaying,
                VisibilityEvaluator = () =>
                {
                    if (_rawImage == null)
                    {
                        return false;
                    }

                    return _rawImage.isActiveAndEnabled && !_rawImage.canvasRenderer.cull;
                }
            };
        }
        private void OnAnimationPaused(LottieAnimation animation)
        {
            Paused.Invoke(this);
        }
        private void OnAnimationStopped(LottieAnimation animation)
        {
            Stopped.Invoke(this);
        }

        private void OnAnimationResumed(LottieAnimation animation) => Resumed.Invoke(this);
        private void OnAnimationCompleted(LottieAnimation animation) => Completed.Invoke(this);
        private void OnLoopCompleted(LottieAnimation animation, int count) => LoopCompleted.Invoke(count);
        private void OnMarkerReached(LottieAnimation animation, LottieMarker marker, int count) => MarkerReached.Invoke(marker.Name, count);
        private void OnFramePresented(LottieAnimation animation, int frame) => FramePresented.Invoke(frame);
    }
}
