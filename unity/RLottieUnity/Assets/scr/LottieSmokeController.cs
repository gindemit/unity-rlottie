using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using LottiePlugin;
using LottiePlugin.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

[DefaultExecutionOrder(10000)]
public sealed class LottieSmokeController : MonoBehaviour
{
    private const string ResultArgument = "-lottieSmokeResult";
    private const string QuitArgument = "-lottieSmokeQuit";
    private const string ResultEnvironmentVariable = "LOTTIE_SMOKE_RESULT";
    private const string QuitEnvironmentVariable = "LOTTIE_SMOKE_QUIT";
    private const string DefaultResultFileName = "lottie-smoke-result.json";
    private const string AndroidRequestExtra = "lottieSmoke";
    private const string FpsOnlyArgument = "-lottieFpsOnly";
    private const string AndroidFpsOnlyExtra = "lottieFpsOnly";
    private const string FpsOverlayPlayerPrefsKey = "RLottie.ShowFpsOverlay";
    private const float AnimationTimeoutSeconds = 5f;
    private const float ReadbackTimeoutSeconds = 5f;
    private const float ImageDownloadTimeoutSeconds = 20f;
    private const int MinimumChangedFrames = 3;
    private const int DefaultLifecycleCycles = 12;

    [Serializable]
    private sealed class SmokeResult
    {
        public int schemaVersion = 5;
        public int completedLifecycleCycles;
        public bool passed;
        public string platform;
        public string graphicsApi;
        public string graphicsDevice;
        public string graphicsDeviceVendor;
        public int graphicsDeviceVendorId;
        public int graphicsDeviceId;
        public string graphicsDeviceVersion;
        public string operatingSystem;
        public string colorSpace;
        public string animatedImageUploadBackend;
        public string animatedButtonUploadBackend;
        public string error;
        public List<SmokeCheck> checks = new List<SmokeCheck>();
    }

    [Serializable]
    private sealed class SmokeCheck
    {
        public string name;
        public bool passed;
        public string details;
    }

    private struct PixelSignature
    {
        public string Hash;
        public int VisiblePixels;
        public Color32 Center;
    }

    private sealed class PixelCapture
    {
        public bool Succeeded;
        public PixelSignature Signature;
        public string Error;
    }

    private sealed class PendingReadbackCleanup
    {
        public AsyncGPUReadbackRequest Request;
        public RenderTexture Texture;
    }

    private SmokeResult _result;
    private string _resultPath;
    private bool _quitWhenComplete;
    private bool _forceShowFps;
    private bool _showFps;
    private float _fpsElapsed;
    private float _fpsLogElapsed;
    private float _fpsFrameTime;
    private int _fpsFrameCount;
    private float _displayFps;
    private float _displayFrameMilliseconds;
    private readonly GUIContent _fpsContent = new GUIContent("FPS …");
    private GUIStyle _fpsBoxStyle;
    private GUIStyle _fpsLabelStyle;
    private static readonly List<PendingReadbackCleanup> sPendingReadbackCleanup =
        new List<PendingReadbackCleanup>();
    private static int sFpsOverlayEnabled = -1;

    public static bool FpsOverlayEnabled
    {
        get
        {
            if (sFpsOverlayEnabled < 0)
            {
                sFpsOverlayEnabled = PlayerPrefs.GetInt(FpsOverlayPlayerPrefsKey, 1);
            }
            return sFpsOverlayEnabled != 0;
        }
        set
        {
            sFpsOverlayEnabled = value ? 1 : 0;
            PlayerPrefs.SetInt(FpsOverlayPlayerPrefsKey, sFpsOverlayEnabled);
            PlayerPrefs.Save();
        }
    }

    private void Awake()
    {
        _showFps = FpsOverlayEnabled;
    }

    private void Update()
    {
        _showFps = _forceShowFps || FpsOverlayEnabled;
        if (_showFps)
        {
            float deltaTime = Time.unscaledDeltaTime;
            _fpsElapsed += deltaTime;
            _fpsLogElapsed += deltaTime;
            _fpsFrameTime += deltaTime;
            _fpsFrameCount++;
            if (_fpsElapsed >= 0.5f)
            {
                _displayFps = _fpsFrameCount / _fpsFrameTime;
                _displayFrameMilliseconds = 1000f * _fpsFrameTime / _fpsFrameCount;
                _fpsContent.text = string.Format(CultureInfo.InvariantCulture,
                    "FPS {0:F1}  |  {1:F1} ms", _displayFps, _displayFrameMilliseconds);
                _fpsElapsed = 0f;
                _fpsFrameTime = 0f;
                _fpsFrameCount = 0;
            }
            // Keep periodic logcat/player-log telemetry for explicit diagnostic
            // runs only. The default on-screen overlay must not spam logs.
            if (_forceShowFps && _fpsLogElapsed >= 2f)
            {
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "[LottieSmoke] FPS {0:F1}, frame time {1:F1} ms",
                    _displayFps,
                    _displayFrameMilliseconds));
                _fpsLogElapsed = 0f;
            }
        }

        for (int i = sPendingReadbackCleanup.Count - 1; i >= 0; i--)
        {
            PendingReadbackCleanup pending = sPendingReadbackCleanup[i];
            bool done;
            try
            {
                done = pending.Request.done;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[LottieSmoke] Pending readback cleanup failed: " + exception.Message);
                done = true;
            }
            if (!done)
            {
                continue;
            }
            if (pending.Texture != null)
            {
                Destroy(pending.Texture);
            }
            sPendingReadbackCleanup.RemoveAt(i);
        }
    }

    private void OnGUI()
    {
        if (!_showFps)
        {
            return;
        }

        int fontSize = Mathf.Clamp(Screen.height / 48, 22, 48);
        if (_fpsBoxStyle == null || _fpsBoxStyle.fontSize != fontSize)
        {
            _fpsBoxStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = fontSize,
                alignment = TextAnchor.MiddleCenter
            };
            _fpsLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _fpsLabelStyle.normal.textColor = Color.white;
        }

        Rect safeArea = Screen.safeArea;
        Vector2 size = _fpsLabelStyle.CalcSize(_fpsContent);
        float width = Mathf.Min(Mathf.Ceil(size.x) + 24f, Mathf.Max(1f, safeArea.width - 32f));
        var rect = new Rect(safeArea.xMax - width - 16f, Screen.height - safeArea.yMax + 16f,
            width, Mathf.Ceil(size.y) + 12f);
        GUI.Box(rect, GUIContent.none, _fpsBoxStyle);
        GUI.Label(rect, _fpsContent, _fpsLabelStyle);
    }

    private IEnumerator Start()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        if (HasArgument(arguments, "-lottieBenchmarkMatrix"))
        {
            yield break;
        }

        bool fpsOnly = HasArgument(arguments, FpsOnlyArgument) || IsAndroidFpsOnlyRequested();
        if (fpsOnly)
        {
            _forceShowFps = true;
            _showFps = true;
            yield break;
        }

        _resultPath = GetArgument(arguments, ResultArgument, string.Empty);
#if UNITY_WEBGL && !UNITY_EDITOR
        if (string.IsNullOrEmpty(_resultPath) && HasPageParameter("lottieSmoke=true"))
        {
            _resultPath = Path.Combine(Application.persistentDataPath, DefaultResultFileName);
        }
#endif
        if (string.IsNullOrEmpty(_resultPath) && Application.platform == RuntimePlatform.Android)
        {
            if (!IsAndroidSmokeRequested())
            {
                yield break;
            }
            _resultPath = Path.Combine(Application.persistentDataPath, DefaultResultFileName);
        }
        if (string.IsNullOrEmpty(_resultPath))
        {
            _resultPath = Environment.GetEnvironmentVariable(ResultEnvironmentVariable);
        }
        if (string.IsNullOrEmpty(_resultPath))
        {
            yield break;
        }
        if (!Path.IsPathRooted(_resultPath))
        {
            _resultPath = Path.Combine(Application.persistentDataPath, _resultPath);
        }

        _forceShowFps = true;
        _showFps = true;
        _quitWhenComplete = HasArgument(arguments, QuitArgument) || IsQuitEnvironmentVariableSet();
        FindObjectOfType<LottieBenchmarkController>()?.ClosePanel();
        _result = new SmokeResult
        {
            platform = Application.platform.ToString(),
            graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
            graphicsDevice = SystemInfo.graphicsDeviceName,
            graphicsDeviceVendor = SystemInfo.graphicsDeviceVendor,
            graphicsDeviceVendorId = SystemInfo.graphicsDeviceVendorID,
            graphicsDeviceId = SystemInfo.graphicsDeviceID,
            graphicsDeviceVersion = SystemInfo.graphicsDeviceVersion,
            operatingSystem = SystemInfo.operatingSystem,
            colorSpace = QualitySettings.activeColorSpace.ToString()
        };

        AnimatedButton animatedButton = FindObjectOfType<AnimatedButton>();
        AnimatedImage animatedImage = FindObjectOfType<AnimatedImage>();
        Record("animatedButtonFound", animatedButton != null, animatedButton == null ? "Missing AnimatedButton." : animatedButton.name);
        Record("animatedImageFound", animatedImage != null, animatedImage == null ? "Missing AnimatedImage." : animatedImage.name);
        if (animatedButton == null || animatedImage == null)
        {
            Complete("The smoke scene is missing a required component.");
            yield break;
        }

        LottieAnimation buttonAnimation = animatedButton.Animation;
        LottieAnimation imageAnimation = animatedImage.Animation;
        Record("animatedButtonLoaded", buttonAnimation != null, DescribeAnimation(buttonAnimation));
        Record("animatedImageLoaded", imageAnimation != null, DescribeAnimation(imageAnimation));
        if (buttonAnimation == null || imageAnimation == null)
        {
            Complete("A scene animation did not load during component startup.");
            yield break;
        }

        LottieTextureUploadBackend buttonBackend = buttonAnimation.TextureUploadBackend;
        LottieTextureUploadBackend imageBackend = imageAnimation.TextureUploadBackend;
        _result.animatedButtonUploadBackend = buttonBackend.ToString();
        _result.animatedImageUploadBackend = imageBackend.ToString();
#if UNITY_WEBGL && !UNITY_EDITOR
        if (HasPageParameter("lottieFailNativeUploads=true"))
        {
            yield return ValidateWebGLUploadFailure(animatedButton, animatedImage);
            Complete(null);
            yield break;
        }
#endif
        Record("animatedButtonStartsAtFirstFrame", buttonAnimation.CurrentFrame == 0,
            "currentFrame=" + buttonAnimation.CurrentFrame.ToString(CultureInfo.InvariantCulture));
        Record("animatedImageStartsAtFirstFrame", imageAnimation.CurrentFrame == 0,
            "currentFrame=" + imageAnimation.CurrentFrame.ToString(CultureInfo.InvariantCulture));
        Record("animatedImagePlayOnAwake", imageAnimation.IsPlaying,
            "isPlaying=" + imageAnimation.IsPlaying.ToString(CultureInfo.InvariantCulture));

        yield return new WaitForEndOfFrame();

        Debug.Log("[LottieSmoke] Capturing initial textures.");
        var buttonInitialCapture = new PixelCapture();
        // The untouched button stays on frame zero. Its first upload can still be in the
        // render-thread queue when the scene finishes its first Unity frame.
        int buttonReadbacks = 0;
        float firstFrameDeadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        do
        {
            yield return CaptureTexture(buttonAnimation.OutputTexture, buttonAnimation.TextureUploadBackend, buttonInitialCapture);
            buttonReadbacks++;
            if (!buttonInitialCapture.Succeeded || buttonInitialCapture.Signature.VisiblePixels > 4)
                break;
            yield return new WaitForEndOfFrame();
        }
        while (buttonAnimation.CurrentFrame == 0 && Time.realtimeSinceStartup < firstFrameDeadline);
        var imageInitialCapture = new PixelCapture();
        yield return CaptureTexture(imageAnimation.OutputTexture, imageAnimation.TextureUploadBackend, imageInitialCapture);
        if (!buttonInitialCapture.Succeeded || !imageInitialCapture.Succeeded)
        {
            Record("initialPixelsReadable", false, buttonInitialCapture.Error ?? imageInitialCapture.Error);
            Complete("Could not read the initial rendered textures.");
            yield break;
        }
        PixelSignature buttonInitial = buttonInitialCapture.Signature;
        PixelSignature imageInitial = imageInitialCapture.Signature;

        Record("animatedButtonFirstFrameVisible", buttonAnimation.CurrentFrame == 0 && buttonInitial.VisiblePixels > 4,
            DescribeSignature(buttonInitial) + ", readbacks=" + buttonReadbacks);
        Record("animatedImageFirstFrameVisible", imageInitial.VisiblePixels > 4,
            DescribeSignature(imageInitial));

        int presentedFrame = -1;
        UnityEngine.Events.UnityAction<int> onFramePresented = frame => presentedFrame = frame;
        animatedImage.FramePresented.AddListener(onFramePresented);
        int imageStartFrame = imageAnimation.CurrentFrame;
        float imageDeadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        while (FrameDistance(imageStartFrame, imageAnimation.CurrentFrame, imageAnimation.TotalFramesCount) < MinimumChangedFrames &&
               Time.realtimeSinceStartup < imageDeadline)
        {
            yield return new WaitForEndOfFrame();
        }

        PixelSignature imageLater = default;
        string imageLaterError = null;
        bool imageCaptured = false;
        float imagePixelDeadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        do
        {
            var capture = new PixelCapture();
            yield return CaptureTexture(imageAnimation.OutputTexture, imageAnimation.TextureUploadBackend, capture);
            imageCaptured = capture.Succeeded;
            imageLater = capture.Signature;
            imageLaterError = capture.Error;
            if (imageCaptured && imageInitial.Hash != imageLater.Hash)
            {
                break;
            }

            yield return new WaitForEndOfFrame();
        }
        while (Time.realtimeSinceStartup < imagePixelDeadline);

        animatedImage.FramePresented.RemoveListener(onFramePresented);
        Record("animatedImageReportsPresentedFrame",
            presentedFrame >= 0 && presentedFrame < imageAnimation.TotalFramesCount,
            "presentedFrame=" + presentedFrame.ToString(CultureInfo.InvariantCulture));
        Record("animatedImageAdvances", imageAnimation.CurrentFrame != imageStartFrame,
            "from=" + imageStartFrame.ToString(CultureInfo.InvariantCulture) +
            ", to=" + imageAnimation.CurrentFrame.ToString(CultureInfo.InvariantCulture));
        Record("animatedImagePixelsChange", imageCaptured && imageInitial.Hash != imageLater.Hash,
            imageCaptured ? DescribeTransition(imageInitial, imageLater) : imageLaterError);

        int buttonStartFrame = buttonAnimation.CurrentFrame;
        bool clickReceived = false;
        animatedButton.OnClick.AddListener((_, __) => clickReceived = true);
        animatedButton.OnPointerClick(new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left
        });

        float buttonDeadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        while (FrameDistance(buttonStartFrame, buttonAnimation.CurrentFrame, buttonAnimation.TotalFramesCount) < MinimumChangedFrames &&
               Time.realtimeSinceStartup < buttonDeadline)
        {
            yield return new WaitForEndOfFrame();
        }

        Debug.Log("[LottieSmoke] Capturing post-click button texture.");
        // CurrentFrame advances when an asynchronous draw starts, and its pixels are
        // uploaded on a later Unity frame. Wait for them as for the image above.
        PixelCapture buttonLaterCapture;
        float buttonPixelDeadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        while (true)
        {
            buttonLaterCapture = new PixelCapture();
            yield return CaptureTexture(buttonAnimation.OutputTexture, buttonAnimation.TextureUploadBackend, buttonLaterCapture);
            if ((buttonLaterCapture.Succeeded && buttonInitial.Hash != buttonLaterCapture.Signature.Hash) ||
                Time.realtimeSinceStartup >= buttonPixelDeadline)
            {
                break;
            }
            yield return new WaitForEndOfFrame();
        }
        PixelSignature buttonLater = buttonLaterCapture.Signature;
        Record("animatedButtonAcceptsPress", clickReceived, "onClickInvoked=" + clickReceived.ToString(CultureInfo.InvariantCulture));
        Record("animatedButtonAdvancesAfterPress", buttonAnimation.CurrentFrame != buttonStartFrame,
            "from=" + buttonStartFrame.ToString(CultureInfo.InvariantCulture) +
            ", to=" + buttonAnimation.CurrentFrame.ToString(CultureInfo.InvariantCulture));
        Record("animatedButtonPixelsChangeAfterPress", buttonLaterCapture.Succeeded && buttonInitial.Hash != buttonLater.Hash,
            buttonLaterCapture.Succeeded ? DescribeTransition(buttonInitial, buttonLater) : buttonLaterCapture.Error);

        yield return ValidateCalibrationColors();
        yield return ValidateSemanticColorOverrides();
        yield return ValidateImageAssets();
#if UNITY_WEBGL && !UNITY_EDITOR
        yield return ValidateWebGLUploadPaths();
#endif
        TextAsset lifecycleAsset = Resources.Load<TextAsset>("device_color_calibration_alpha");
        if (lifecycleAsset == null)
        {
            Complete("Missing device_color_calibration_alpha resource.");
            yield break;
        }
        string lifecycleJson = lifecycleAsset.text;
        yield return ValidateAsyncFrame(lifecycleJson, imageBackend);
        yield return RunLifecycleStress(lifecycleJson, imageBackend, GetLifecycleCycles(arguments));

        Debug.Log("[LottieSmoke] Smoke checks complete; writing result.");
        bool sameBackends = buttonAnimation.TextureUploadBackend == buttonBackend && imageAnimation.TextureUploadBackend == imageBackend;
        Complete(sameBackends ? null : "Scene upload backend changed during smoke run. Final button=" +
            buttonAnimation.TextureUploadBackend + ", image=" + imageAnimation.TextureUploadBackend);
    }

    private IEnumerator ValidateCalibrationColors()
    {
        TextAsset json = Resources.Load<TextAsset>("device_color_calibration_bars");
        if (json == null)
        {
            Record("exactColorCalibration", false, "Missing device_color_calibration_bars resource.");
            yield break;
        }

        LottieAnimation animation = null;
        Texture2D readable = null;
        RenderTexture temporary = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            animation = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 512, 512);
            animation.DrawOneFrame(0);
            yield return new WaitForEndOfFrame();

            temporary = RenderTexture.GetTemporary(
                512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(animation.OutputTexture, temporary);
            RenderTexture.active = temporary;
            readable = new Texture2D(512, 512, TextureFormat.RGBA32, false, true);
            readable.ReadPixels(new Rect(0, 0, 512, 512), 0, 0, false);
            readable.Apply(false, false);

            int[] centers = { 36, 99, 162, 225, 288, 351, 414, 477 };
            Color32[] expected =
            {
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 0, 255),
                new Color32(0, 255, 255, 255),
                new Color32(0, 255, 0, 255),
                new Color32(255, 0, 255, 255),
                new Color32(255, 0, 0, 255),
                new Color32(0, 0, 255, 255),
                new Color32(0, 0, 0, 255)
            };
            const int tolerance = 3;
            bool passed = true;
            string details = "backend=" + animation.TextureUploadBackend +
                ", colorSpace=" + QualitySettings.activeColorSpace;
            for (int index = 0; index < centers.Length; index++)
            {
                Color32 actual = readable.GetPixel(centers[index], 256);
                Color32 target = expected[index];
                bool matches = Math.Abs(actual.r - target.r) <= tolerance &&
                    Math.Abs(actual.g - target.g) <= tolerance &&
                    Math.Abs(actual.b - target.b) <= tolerance &&
                    Math.Abs(actual.a - target.a) <= tolerance;
                if (!matches)
                {
                    passed = false;
                    details += ", bar=" + index.ToString(CultureInfo.InvariantCulture) +
                        " expected=" + target + " actual=" + actual;
                    break;
                }
            }

            // Saturated RGB/CMY bars catch channel-order errors but cannot
            // distinguish correct sRGB sampling from an accidental linear
            // texture. The grayscale row exercises intermediate values. Since
            // the readback target is explicitly linear, a Linear project must
            // contain the sRGB-to-linear conversion performed while sampling.
            string grayscale = string.Empty;
            for (int index = 0; passed && index < centers.Length; index++)
            {
                byte encoded = (byte)Mathf.RoundToInt(index * 255f / (centers.Length - 1));
                byte expectedChannel = QualitySettings.activeColorSpace == ColorSpace.Linear
                    ? (byte)Mathf.RoundToInt(Mathf.GammaToLinearSpace(encoded / 255f) * 255f)
                    : encoded;
                Color32 target = new Color32(expectedChannel, expectedChannel, expectedChannel, 255);
                Color32 actual = readable.GetPixel(centers[index], 340);
                grayscale += (index == 0 ? string.Empty : "/") + actual.r.ToString(CultureInfo.InvariantCulture);
                bool matches = Math.Abs(actual.r - target.r) <= tolerance &&
                    Math.Abs(actual.g - target.g) <= tolerance &&
                    Math.Abs(actual.b - target.b) <= tolerance &&
                    Math.Abs(actual.a - target.a) <= tolerance;
                if (!matches)
                {
                    passed = false;
                    details += ", grayscaleStep=" + index.ToString(CultureInfo.InvariantCulture) +
                        " encoded=" + encoded.ToString(CultureInfo.InvariantCulture) +
                        " expectedLinearReadback=" + target + " actual=" + actual;
                }
            }
            Record("exactColorCalibration", passed, details + ", grayscale=" + grayscale);
        }
        finally
        {
            RenderTexture.active = previous;
            if (readable != null)
            {
                Destroy(readable);
            }
            if (temporary != null)
            {
                RenderTexture.ReleaseTemporary(temporary);
            }
            if (animation != null)
            {
                animation.Dispose();
            }
        }
    }

    private IEnumerator ValidateSemanticColorOverrides()
    {
        TextAsset json = Resources.Load<TextAsset>("semantic_palette");
        if (json == null)
        {
            Record("semanticColorOverrides", false, "Missing semantic_palette resource.");
            yield break;
        }

        LottieAnimation baseline = null;
        LottieAnimation fill = null;
        LottieAnimation stroke = null;
        LottieAnimation batched = null;
        try
        {
            baseline = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 16, 16);
            fill = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 16, 16);
            stroke = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 16, 16);
            batched = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 16, 16,
                new LottieAnimationOptions
                {
                    ColorOverrides = new[]
                    {
                        LottieColorOverride.Fill("**.palette.base", Color.green),
                        LottieColorOverride.Stroke("**.palette.ink", Color.blue)
                    }
                });

            baseline.DrawOneFrame(0);
            fill.DrawOneFrame(0);
            stroke.DrawOneFrame(0);
            yield return new WaitForEndOfFrame();

            fill.SetFillColor("**.palette.base", Color.green);
            stroke.SetStrokeColor("**.palette.ink", Color.blue);
            fill.DrawOneFrame(1);
            stroke.DrawOneFrame(1);
            batched.DrawOneFrame(0);
            yield return new WaitForEndOfFrame();

            var baselineCapture = new PixelCapture();
            var fillCapture = new PixelCapture();
            var strokeCapture = new PixelCapture();
            var batchCapture = new PixelCapture();
            yield return CaptureTexture(baseline.OutputTexture, baseline.TextureUploadBackend, baselineCapture);
            yield return CaptureTexture(fill.OutputTexture, fill.TextureUploadBackend, fillCapture);
            yield return CaptureTexture(stroke.OutputTexture, stroke.TextureUploadBackend, strokeCapture);
            yield return CaptureTexture(batched.OutputTexture, batched.TextureUploadBackend, batchCapture);

            bool captured = baselineCapture.Succeeded && fillCapture.Succeeded &&
                strokeCapture.Succeeded && batchCapture.Succeeded;
            bool passed = captured &&
                baselineCapture.Signature.Hash != fillCapture.Signature.Hash &&
                baselineCapture.Signature.Hash != strokeCapture.Signature.Hash &&
                batchCapture.Signature.Hash != baselineCapture.Signature.Hash &&
                batchCapture.Signature.Hash != fillCapture.Signature.Hash &&
                batchCapture.Signature.Hash != strokeCapture.Signature.Hash;
            string details = captured
                ? "backend=" + batched.TextureUploadBackend +
                    ", baseline=" + baselineCapture.Signature.Hash +
                    ", fill=" + fillCapture.Signature.Hash +
                    ", stroke=" + strokeCapture.Signature.Hash +
                    ", batch=" + batchCapture.Signature.Hash
                : baselineCapture.Error ?? fillCapture.Error ?? strokeCapture.Error ?? batchCapture.Error;
            Record("semanticColorOverrides", passed, details);
        }
        finally
        {
            baseline?.Dispose();
            fill?.Dispose();
            stroke?.Dispose();
            batched?.Dispose();
        }
    }

    private IEnumerator ValidateImageAssets()
    {
        const string checkName = "externalImageMatchesEmbedded";
        const string relativePath = "LottieImageSmoke/animation.json";
        TextAsset original = Resources.Load<TextAsset>("image_smoke_embedded");
        if (original == null)
        {
            Record(checkName, false, "Missing image_smoke_embedded resource.");
            yield break;
        }

        using (var cancellation = new CancellationTokenSource())
        {
            var download = LottieImageDownloads.LoadStreamingAssetAsync(relativePath, cancellation.Token);
            float deadline = Time.realtimeSinceStartup + ImageDownloadTimeoutSeconds;
            while (!download.IsCompleted && Time.realtimeSinceStartup < deadline)
                yield return null;

            if (!download.IsCompleted)
            {
                cancellation.Cancel();
                Record(checkName, false, "Timed out loading " + relativePath + ".");
                yield break;
            }
            if (download.IsCanceled || download.IsFaulted)
            {
                Record(checkName, false, download.Exception?.GetBaseException().Message ?? "Image download cancelled.");
                yield break;
            }

            using (var embedded = LottieAnimation.LoadFromJsonData(original.text, string.Empty, 32, 32))
            using (var external = LottieAnimation.LoadFromJsonData(download.Result, string.Empty, 32, 32))
            {
                var baseline = new PixelCapture();
                var result = new PixelCapture();
                yield return CaptureImageFrame(embedded, baseline);
                yield return CaptureImageFrame(external, result);
                Color32 center = baseline.Signature.Center;
                // The capture target is linear, so a Linear project reads back decoded sRGB.
                int minimumGreen = QualitySettings.activeColorSpace == ColorSpace.Linear
                    ? Mathf.RoundToInt(Mathf.GammaToLinearSpace(252 / 255f) * 255f)
                    : 252;
                bool rendersGreen = center.r <= 3 && center.g >= minimumGreen && center.b <= 3 && center.a >= 252 &&
                    baseline.Signature.VisiblePixels > 16;
                bool passed = rendersGreen && baseline.Succeeded && result.Succeeded &&
                    baseline.Signature.Hash == result.Signature.Hash;
                Record(checkName, passed, baseline.Error ?? result.Error ??
                    ("center=" + center + ", backend=" + external.TextureUploadBackend + ", " +
                     DescribeTransition(baseline.Signature, result.Signature)));
            }
        }
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    /// <summary>
    /// Compares GPU-visible pixels of the native upload with the managed upload
    /// that an application can request. No native upload failure is injected, so
    /// this does not cover the automatic recovery path.
    /// </summary>
    private IEnumerator ValidateWebGLUploadPaths()
    {
        const string managedCheck = "webglManagedUploadMatchesNative";
        const string immediateCheck = "webglImmediateReadbackSeesUpload";
        const int firstFrame = 0;
        const int secondFrame = 30;
        TextAsset json = Resources.Load<TextAsset>("device_color_calibration_alpha");
        if (json == null)
        {
            Record(managedCheck, false, "Missing device_color_calibration_alpha resource.");
            yield break;
        }

        var managedOptions = new LottieAnimationOptions { UseManagedTextureUpload = true };
        using (LottieAnimation managed = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 101, 83, managedOptions))
        using (LottieAnimation native = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 101, 83))
        {
            managed.DrawOneFrame(firstFrame);
            Color32[] managedFirst = ReadPixelsImmediately(managed.OutputTexture);
            managed.DrawOneFrame(secondFrame);
            Color32[] managedSecond = ReadPixelsImmediately(managed.OutputTexture);

            // The upload pump runs in LateUpdate, so end-of-frame is the earliest
            // point in the same Unity frame at which the upload can be sampled.
            // Drawing a second frame into the already sampled texture catches a
            // stale Blit, since no Texture.IncrementUpdateCount() call is made.
            // There is deliberately no retry and no asynchronous readback here.
            native.DrawOneFrame(firstFrame);
            yield return new WaitForEndOfFrame();
            Color32[] nativeFirst = ReadPixelsImmediately(native.OutputTexture);
            native.DrawOneFrame(secondFrame);
            yield return new WaitForEndOfFrame();
            Color32[] nativeSecond = ReadPixelsImmediately(native.OutputTexture);

            const int tolerance = 3;
            // Without distinct frames, a stale or blank texture could pass.
            int managedFrames = MaximumDifference(managedFirst, managedSecond);
            int nativeFrames = MaximumDifference(nativeFirst, nativeSecond);
            int firstDifference = MaximumDifference(nativeFirst, managedFirst);
            int secondDifference = MaximumDifference(nativeSecond, managedSecond);
            bool pixelsMatch = managedFrames > 32 && nativeFrames > 32 &&
                firstDifference <= tolerance && secondDifference <= tolerance;
            // The shader backend needs a shader that players strip unless the
            // project includes it; the plugin then converts on the CPU instead.
            bool managedBackend =
                managed.TextureUploadBackend == LottieTextureUploadBackend.WebGLShaderConversion ||
                managed.TextureUploadBackend == LottieTextureUploadBackend.WebGLManagedTextureUpload;
            string details = string.Format(CultureInfo.InvariantCulture,
                "colorSpace={0}, native={1}, managed={2}, changeBetweenFrames={3}/{4}, nativeVsManaged={5}/{6}",
                QualitySettings.activeColorSpace, native.TextureUploadBackend, managed.TextureUploadBackend,
                nativeFrames, managedFrames, firstDifference, secondDifference);
            Record(managedCheck, managedBackend && pixelsMatch, details);
            Record(immediateCheck, pixelsMatch &&
                native.TextureUploadBackend == LottieTextureUploadBackend.NativeWebGL, details);
        }
    }

    /// <summary>
    /// Runs instead of the normal checks when webgl-smoke-server.js makes every
    /// native upload fail. Registration still succeeds, as it does after a real
    /// upload error.
    /// </summary>
    private IEnumerator ValidateWebGLUploadFailure(AnimatedButton button, AnimatedImage image)
    {
        const string singleDrawCheck = "webglFailedUploadShowsSingleDraw";
        const int firstFrame = 0;
        const int secondFrame = 30;
        const int tolerance = 3;
        TextAsset json = Resources.Load<TextAsset>("device_color_calibration_alpha");
        if (json == null)
        {
            Record(singleDrawCheck, false, "Missing device_color_calibration_alpha resource.");
            yield break;
        }

        var managedOptions = new LottieAnimationOptions { UseManagedTextureUpload = true };
        using (LottieAnimation managed = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 101, 83, managedOptions))
        using (LottieAnimation native = LottieAnimation.LoadFromJsonData(json.text, string.Empty, 101, 83))
        {
            managed.DrawOneFrame(firstFrame);
            Color32[] managedFirst = ReadPixelsImmediately(managed.OutputTexture);
            managed.DrawOneFrame(secondFrame);
            Color32[] managedSecond = ReadPixelsImmediately(managed.OutputTexture);
            bool distinctFrames = MaximumDifference(managedFirst, managedSecond) > 32;

            LottieTextureUploadBackend initialBackend = native.TextureUploadBackend;
            native.DrawOneFrame(secondFrame);
            int difference = byte.MaxValue;
            int waitedFrames = 0;
            while (difference > tolerance && waitedFrames < 10)
            {
                yield return new WaitForEndOfFrame();
                waitedFrames++;
                difference = MaximumDifference(ReadPixelsImmediately(native.OutputTexture), managedSecond);
            }
            Record(singleDrawCheck, distinctFrames && difference <= tolerance &&
                initialBackend == LottieTextureUploadBackend.NativeWebGL,
                string.Format(CultureInfo.InvariantCulture, "initialBackend={0}, difference={1}, waitedFrames={2}",
                    initialBackend, difference, waitedFrames));

            // One upload may be retried. After that the instance must stay on
            // managed upload and show each frame as soon as it is drawn.
            for (int draw = 0; draw < 4; draw++)
            {
                native.DrawOneFrame(firstFrame);
                yield return new WaitForEndOfFrame();
            }
            int firstDifference = MaximumDifference(ReadPixelsImmediately(native.OutputTexture), managedFirst);
            native.DrawOneFrame(secondFrame);
            int secondDifference = MaximumDifference(ReadPixelsImmediately(native.OutputTexture), managedSecond);
            Record("webglRepeatedUploadFailureUsesManagedUpload", distinctFrames &&
                native.TextureUploadBackend == LottieTextureUploadBackend.WebGLManagedTextureUpload &&
                firstDifference <= tolerance && secondDifference <= tolerance,
                string.Format(CultureInfo.InvariantCulture, "backend={0}, difference={1}/{2}",
                    native.TextureUploadBackend, firstDifference, secondDifference));
        }

        // The button uploads only its first frame until it is pressed.
        button.OnPointerClick(new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left
        });
        float deadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        while ((button.Animation.TextureUploadBackend != LottieTextureUploadBackend.WebGLManagedTextureUpload ||
                image.Animation.TextureUploadBackend != LottieTextureUploadBackend.WebGLManagedTextureUpload) &&
               Time.realtimeSinceStartup < deadline)
        {
            yield return new WaitForEndOfFrame();
        }
        _result.animatedButtonUploadBackend = button.Animation.TextureUploadBackend.ToString();
        _result.animatedImageUploadBackend = image.Animation.TextureUploadBackend.ToString();
        Color32[] imageBefore = ReadPixelsImmediately(image.Animation.OutputTexture);
        int imageDifference = 0;
        deadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        while (imageDifference <= 32 && Time.realtimeSinceStartup < deadline)
        {
            yield return new WaitForEndOfFrame();
            imageDifference = MaximumDifference(ReadPixelsImmediately(image.Animation.OutputTexture), imageBefore);
        }
        Record("webglSceneAnimatesWithManagedUpload", imageDifference > 32 &&
            button.Animation.TextureUploadBackend == LottieTextureUploadBackend.WebGLManagedTextureUpload &&
            image.Animation.TextureUploadBackend == LottieTextureUploadBackend.WebGLManagedTextureUpload,
            "button=" + _result.animatedButtonUploadBackend + ", image=" + _result.animatedImageUploadBackend +
            ", imageDifference=" + imageDifference.ToString(CultureInfo.InvariantCulture));
    }

    private static bool HasPageParameter(string parameter)
    {
        Uri page;
        return Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out page) &&
            Array.IndexOf(page.Query.TrimStart('?').Split('&'), parameter) >= 0;
    }

    private static Color32[] ReadPixelsImmediately(Texture source)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture temporary = RenderTexture.GetTemporary(
            source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Texture2D readable = null;
        try
        {
            Graphics.Blit(source, temporary);
            RenderTexture.active = temporary;
            readable = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
            readable.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
            return readable.GetPixels32();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(temporary);
            if (readable != null)
            {
                Destroy(readable);
            }
        }
    }

    private static int MaximumDifference(Color32[] first, Color32[] second)
    {
        if (first.Length != second.Length)
        {
            return byte.MaxValue;
        }
        int maximum = 0;
        for (int i = 0; i < first.Length; i++)
        {
            maximum = Math.Max(maximum, Math.Max(
                Math.Max(Math.Abs(first[i].r - second[i].r), Math.Abs(first[i].g - second[i].g)),
                Math.Max(Math.Abs(first[i].b - second[i].b), Math.Abs(first[i].a - second[i].a))));
        }
        return maximum;
    }
#endif

    private static IEnumerator CaptureImageFrame(LottieAnimation animation, PixelCapture capture)
    {
        animation.DrawOneFrame(0);
        float deadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
        do
        {
            yield return new WaitForEndOfFrame();
            yield return CaptureTexture(animation.OutputTexture, animation.TextureUploadBackend, capture);
            if (!capture.Succeeded || capture.Signature.VisiblePixels > 16)
                yield break;
        }
        while (Time.realtimeSinceStartup < deadline);
    }

    private IEnumerator ValidateAsyncFrame(string json, LottieTextureUploadBackend expectedBackend)
    {
        // Use an odd row width and a non-square texture so padded uploads are observable.
        using (LottieAnimation animation = LottieAnimation.LoadFromJsonData(json, string.Empty, 101, 83))
        {
            var reference = new PixelCapture();
            animation.DrawOneFrame(30);
            yield return new WaitForEndOfFrame();
            yield return CaptureTexture(animation.OutputTexture, animation.TextureUploadBackend, reference);

            var initial = new PixelCapture();
            animation.DrawOneFrame(0);
            yield return new WaitForEndOfFrame();
            yield return CaptureTexture(animation.OutputTexture, animation.TextureUploadBackend, initial);
            if (!reference.Succeeded || !initial.Succeeded || reference.Signature.VisiblePixels == 0 ||
                initial.Signature.VisiblePixels == 0 || reference.Signature.Hash == initial.Signature.Hash)
            {
                Record("asyncFrameMatchesSync", false, reference.Error ?? initial.Error ??
                    "Synchronous frames 30 and 0 must have distinct visible pixels.");
                yield break;
            }

            animation.DrawOneFrameAsyncPrepare(30);
            var actual = new PixelCapture();
            float deadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
            do
            {
                animation.DrawOneFrameAsyncGetResult();
                yield return new WaitForEndOfFrame();
                yield return CaptureTexture(animation.OutputTexture, animation.TextureUploadBackend, actual);
                if (!actual.Succeeded || actual.Signature.Hash == reference.Signature.Hash)
                    break;
            }
            while (Time.realtimeSinceStartup < deadline);
            Record("asyncFrameMatchesSync", actual.Succeeded && actual.Signature.Hash == reference.Signature.Hash &&
                animation.TextureUploadBackend == expectedBackend,
                actual.Error ?? ("expected=" + reference.Signature.Hash + ", actual=" + actual.Signature.Hash +
                    ", backend=" + animation.TextureUploadBackend));
        }
    }

    private IEnumerator RunLifecycleStress(string json, LottieTextureUploadBackend expectedBackend, int cycles)
    {
        for (int cycle = 0; cycle < cycles; cycle++)
        {
            uint size = (uint)(64 + cycle % 4 * 32);
            Texture output;
            using (LottieAnimation animation = LottieAnimation.LoadFromJsonData(json, string.Empty, size, size))
            {
                if (animation.TextureUploadBackend != expectedBackend)
                {
                    Record("animationLifecycleStress", false,
                        "Upload backend changed from " + expectedBackend + " to " +
                        animation.TextureUploadBackend + " during cycle " + cycle + ".");
                    yield break;
                }
                int frame = (int)(cycle * 7 % animation.TotalFramesCount);
                var capture = new PixelCapture();
                if ((cycle & 1) == 0)
                {
                    animation.DrawOneFrame(frame);
                    yield return new WaitForEndOfFrame();
                    yield return CaptureTexture(animation.OutputTexture, animation.TextureUploadBackend, capture);
                }
                else
                {
                    animation.DrawOneFrameAsyncPrepare(frame);
                    float asyncDeadline = Time.realtimeSinceStartup + AnimationTimeoutSeconds;
                    do
                    {
                        animation.DrawOneFrameAsyncGetResult();
                        yield return new WaitForEndOfFrame();
                        capture = new PixelCapture();
                        yield return CaptureTexture(
                            animation.OutputTexture,
                            animation.TextureUploadBackend,
                            capture);
                        if (capture.Succeeded && capture.Signature.VisiblePixels > 0)
                        {
                            break;
                        }
                    }
                    while (Time.realtimeSinceStartup < asyncDeadline);
                }

                if (!capture.Succeeded || capture.Signature.VisiblePixels == 0)
                {
                    Record("animationLifecycleStress", false,
                        "Cycle " + cycle + " produced no readable pixels: " +
                        (capture.Error ?? DescribeSignature(capture.Signature)));
                    yield break;
                }
                // Dispose with a new render outstanding, before its result is consumed.
                animation.DrawOneFrameAsyncPrepare(frame);
                if (animation.TextureUploadBackend != expectedBackend)
                {
                    Record("animationLifecycleStress", false, "Backend changed during cycle " + cycle +
                        ": expected=" + expectedBackend + ", actual=" + animation.TextureUploadBackend);
                    yield break;
                }
                output = animation.OutputTexture;
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            if (output != null)
            {
                Record("disposedOutputTexturesReleased", false, "Output texture survived disposal at cycle " + cycle);
                yield break;
            }
            _result.completedLifecycleCycles++;
        }
        Record("disposedOutputTexturesReleased", true, "Released output texture after each pending render.");
        Record("animationLifecycleStress", true,
            "completedCycles=" + _result.completedLifecycleCycles.ToString(CultureInfo.InvariantCulture) +
            ", backend=" + expectedBackend);
    }

    private void Record(string name, bool passed, string details)
    {
        _result.checks.Add(new SmokeCheck
        {
            name = name,
            passed = passed,
            details = details ?? string.Empty
        });
    }

    private void Complete(string error)
    {
        _result.error = error ?? string.Empty;
        _result.passed = string.IsNullOrEmpty(error);
        for (int i = 0; i < _result.checks.Count; i++)
        {
            if (!_result.checks[i].passed)
            {
                _result.passed = false;
                break;
            }
        }

        try
        {
            WriteResultAtomically(_resultPath, JsonUtility.ToJson(_result, true));
        }
        catch (Exception exception)
        {
            _result.passed = false;
            Debug.LogException(exception);
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        // Expose the completed assertions to browser runners without depending
        // on IndexedDB persistence or console escaping of JSON strings.
        Debug.Log("RLottieSmokeResultBase64:" + Convert.ToBase64String(
            System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(_result))));
#endif

        if (_quitWhenComplete)
        {
            Application.Quit(_result.passed ? 0 : 1);
        }
    }

    private static bool TryCapture(Texture source, LottieTextureUploadBackend backend, out PixelSignature signature, out string error)
    {
        signature = default;
        error = null;
        if (source == null)
        {
            error = "OutputTexture is null.";
            return false;
        }

        if (backend == LottieTextureUploadBackend.ManagedTextureUpload && source is Texture2D managedTexture)
        {
            return TryCaptureManagedTexture(managedTexture, out signature, out error);
        }

        RenderTexture temporary = null;
        Texture2D readable = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            temporary = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(source, temporary);
            RenderTexture.active = temporary;
            readable = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
            readable.ReadPixels(new Rect(0, 0, 64, 64), 0, 0, false);
            readable.Apply(false, false);
            Color32[] pixels = readable.GetPixels32();
            ulong hash = 14695981039346656037UL;
            int visiblePixels = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 pixel = pixels[i];
                if (pixel.a > 8)
                {
                    visiblePixels++;
                }
                hash = HashByte(hash, pixel.r);
                hash = HashByte(hash, pixel.g);
                hash = HashByte(hash, pixel.b);
                hash = HashByte(hash, pixel.a);
            }
            signature = new PixelSignature
            {
                Hash = hash.ToString("x16", CultureInfo.InvariantCulture),
                VisiblePixels = visiblePixels,
                Center = pixels[32 * 64 + 32]
            };
            return true;
        }
        catch (Exception exception)
        {
            error = exception.GetType().Name + ": " + exception.Message;
            return false;
        }
        finally
        {
            RenderTexture.active = previous;
            if (readable != null)
            {
                Destroy(readable);
            }
            if (temporary != null)
            {
                RenderTexture.ReleaseTemporary(temporary);
            }
        }
    }

    private static IEnumerator CaptureTexture(
        Texture source,
        LottieTextureUploadBackend backend,
        PixelCapture capture)
    {
        capture.Succeeded = false;
        capture.Signature = default;
        capture.Error = null;
        // Native OpenGL is GPU-written just like Vulkan and external textures.
        // A synchronous ReadPixels stalls badly on CPU-only hosted llvmpipe, so
        // normalize through the existing bounded 64x64 async readback whenever
        // the platform supports it. Keep TryCapture as the compatibility path
        // for graphics stacks without async readback support.
        bool nativeWritten = backend == LottieTextureUploadBackend.NativeVulkan ||
            backend == LottieTextureUploadBackend.NativeExternalTexture ||
            backend == LottieTextureUploadBackend.NativeOpenGL ||
            backend == LottieTextureUploadBackend.NativeWebGL;
        if (nativeWritten && SystemInfo.supportsAsyncGPUReadback)
        {
            yield return CaptureTextureAsync(source, capture);
            yield break;
        }

        capture.Succeeded = TryCapture(source, backend, out capture.Signature, out capture.Error);
    }

    private static IEnumerator CaptureTextureAsync(
        Texture source,
        PixelCapture capture)
    {
        if (source == null)
        {
            capture.Error = "OutputTexture is null.";
            yield break;
        }

        const int readbackSize = 64;
        if (!TryBeginReadback(source, readbackSize, out RenderTexture intermediate,
                out AsyncGPUReadbackRequest request, out string beginError))
        {
            capture.Error = beginError;
            yield break;
        }
        float deadline = Time.realtimeSinceStartup + ReadbackTimeoutSeconds;
        while (!request.done)
        {
            if (Time.realtimeSinceStartup >= deadline)
            {
                // Keep the dedicated RT alive until the outstanding request
                // completes, then release it from Update without blocking JSON.
                sPendingReadbackCleanup.Add(new PendingReadbackCleanup
                {
                    Request = request,
                    Texture = intermediate
                });
                capture.Error = "Async GPU texture readback timed out after " +
                    ReadbackTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + " seconds.";
                yield break;
            }
            yield return null;
        }
        if (!TryBuildSignature(request, readbackSize, readbackSize,
                out PixelSignature signature, out string signatureError))
        {
            Destroy(intermediate);
            capture.Error = signatureError;
            yield break;
        }
        capture.Signature = signature;
        capture.Succeeded = true;
        Destroy(intermediate);
    }

    private static bool TryBeginReadback(
        Texture source,
        int readbackSize,
        out RenderTexture intermediate,
        out AsyncGPUReadbackRequest request,
        out string error)
    {
        intermediate = null;
        request = default;
        error = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            // Normalize native-written BGRA/external textures through a small
            // RGBA render target shared by every native graphics API.
            intermediate = new RenderTexture(
                readbackSize, readbackSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            intermediate.hideFlags = HideFlags.HideAndDontSave;
            intermediate.Create();
            Graphics.Blit(source, intermediate);
            request = AsyncGPUReadback.Request(intermediate, 0, TextureFormat.RGBA32);
            return true;
        }
        catch (Exception exception)
        {
            if (intermediate != null)
            {
                Destroy(intermediate);
                intermediate = null;
            }
            error = "Could not start async GPU texture readback: " +
                exception.GetType().Name + ": " + exception.Message;
            return false;
        }
        finally
        {
            RenderTexture.active = previous;
        }
    }

    private static bool TryBuildSignature(
        AsyncGPUReadbackRequest request,
        int width,
        int height,
        out PixelSignature signature,
        out string error)
    {
        signature = default;
        error = null;
        try
        {
            if (request.hasError)
            {
                error = "Async GPU texture readback failed.";
                return false;
            }
            var pixels = request.GetData<Color32>();
            int requiredPixels = width * height;
            if (pixels.Length < requiredPixels)
            {
                error = "Async GPU texture readback returned " +
                    pixels.Length.ToString(CultureInfo.InvariantCulture) +
                    " pixels; expected at least " +
                    requiredPixels.ToString(CultureInfo.InvariantCulture) + ".";
                return false;
            }
            ulong hash = 14695981039346656037UL;
            int visiblePixels = 0;
            for (int i = 0; i < requiredPixels; i++)
            {
                Color32 pixel = pixels[i];
                if (pixel.a > 8)
                {
                    visiblePixels++;
                }
                hash = HashByte(hash, pixel.r);
                hash = HashByte(hash, pixel.g);
                hash = HashByte(hash, pixel.b);
                hash = HashByte(hash, pixel.a);
            }
            signature = new PixelSignature
            {
                Hash = hash.ToString("x16", CultureInfo.InvariantCulture),
                VisiblePixels = visiblePixels,
                Center = pixels[height / 2 * width + width / 2]
            };
            return true;
        }
        catch (Exception exception)
        {
            error = "Could not consume async GPU texture readback: " +
                exception.GetType().Name + ": " + exception.Message;
            return false;
        }
    }

    private static bool TryCaptureManagedTexture(Texture2D texture, out PixelSignature signature, out string error)
    {
        signature = default;
        error = null;
        try
        {
            var pixels = texture.GetRawTextureData<byte>();
            int expectedLength = texture.width * texture.height * 4;
            if (pixels.Length < expectedLength)
            {
                error = "Texture pixel buffer is smaller than expected.";
                return false;
            }

            ulong hash = 14695981039346656037UL;
            int visiblePixels = 0;
            for (int sampleY = 0; sampleY < 64; sampleY++)
            {
                int y = sampleY * (texture.height - 1) / 63;
                for (int sampleX = 0; sampleX < 64; sampleX++)
                {
                    int x = sampleX * (texture.width - 1) / 63;
                    int offset = (y * texture.width + x) * 4;
                    byte first = pixels[offset];
                    byte second = pixels[offset + 1];
                    byte third = pixels[offset + 2];
                    byte alpha = pixels[offset + 3];
                    if (alpha > 8)
                    {
                        visiblePixels++;
                    }
                    hash = HashByte(hash, first);
                    hash = HashByte(hash, second);
                    hash = HashByte(hash, third);
                    hash = HashByte(hash, alpha);
                }
            }

            int center = (texture.height / 2 * texture.width + texture.width / 2) * 4;
            signature = new PixelSignature
            {
                Hash = hash.ToString("x16", CultureInfo.InvariantCulture),
                VisiblePixels = visiblePixels,
                Center = new Color32(pixels[center], pixels[center + 1], pixels[center + 2], pixels[center + 3])
            };
            return true;
        }
        catch (Exception exception)
        {
            error = exception.GetType().Name + ": " + exception.Message;
            return false;
        }
    }

    private static ulong HashByte(ulong hash, byte value)
    {
        return (hash ^ value) * 1099511628211UL;
    }

    private static long FrameDistance(int start, int current, long totalFrames)
    {
        if (current >= start)
        {
            return current - start;
        }
        return Math.Max(0L, totalFrames - start + current);
    }

    private static string DescribeAnimation(LottieAnimation animation)
    {
        if (animation == null)
        {
            return "null";
        }
        Texture texture = animation.OutputTexture;
        return string.Format(CultureInfo.InvariantCulture,
            "frames={0}, fps={1:F2}, texture={2}x{3}, backend={4}",
            animation.TotalFramesCount,
            animation.FrameRate,
            texture == null ? 0 : texture.width,
            texture == null ? 0 : texture.height,
            animation.TextureUploadBackend);
    }

    private static string DescribeSignature(PixelSignature signature)
    {
        return "hash=" + signature.Hash + ", visiblePixels=" +
            signature.VisiblePixels.ToString(CultureInfo.InvariantCulture);
    }

    private static string DescribeTransition(PixelSignature first, PixelSignature second)
    {
        return "first=" + DescribeSignature(first) + ", later=" + DescribeSignature(second);
    }

    private static void WriteResultAtomically(string path, string contents)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        string temporaryPath = fullPath + ".tmp";
        File.WriteAllText(temporaryPath, contents);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
        File.Move(temporaryPath, fullPath);
    }

    private static bool HasArgument(string[] arguments, string name)
    {
        for (int i = 0; i < arguments.Length; i++)
        {
            if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsAndroidSmokeRequested()
    {
#if LOTTIE_CI_SMOKE && UNITY_ANDROID && !UNITY_EDITOR
        return true;
#else
        return GetAndroidExtra("getBooleanExtra", AndroidRequestExtra, false);
#endif
    }

    private static bool IsAndroidFpsOnlyRequested()
    {
        return GetAndroidExtra("getBooleanExtra", AndroidFpsOnlyExtra, false);
    }

    private static int GetLifecycleCycles(string[] arguments)
    {
        int cycles;
        if (!int.TryParse(GetArgument(arguments, "-lottieLifecycleCycles", null), out cycles))
            cycles = GetAndroidExtra("getIntExtra", "lottieLifecycleCycles", DefaultLifecycleCycles);
        return Mathf.Clamp(cycles, 1, 10000);
    }

    private static T GetAndroidExtra<T>(string method, string name, T fallback)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaObject intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                return intent.Call<T>(method, name, fallback);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Could not read Android launch extra '" + name + "': " + exception.Message);
        }
#endif
        return fallback;
    }

    private static bool IsQuitEnvironmentVariableSet()
    {
        string value = Environment.GetEnvironmentVariable(QuitEnvironmentVariable);
        return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetArgument(string[] arguments, string name, string fallback)
    {
        for (int i = 0; i < arguments.Length - 1; i++)
        {
            if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return arguments[i + 1];
            }
        }
        return fallback;
    }
}
