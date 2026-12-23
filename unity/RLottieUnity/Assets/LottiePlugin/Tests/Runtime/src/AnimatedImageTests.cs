using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LottiePlugin.UI;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Unity.Collections;

namespace LottiePlugin.Tests.Runtime
{
    public class AnimatedImageTests
    {
        private TextAsset _lottieAnimation;
        private AnimatedImage _animatedImage;

#if UNITY_IOS || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        public enum NativeTextureRelease
        {
            Dispose,
            DisposeAfterTextureDestroyed,
            ManagedFallback
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal", EntryPoint = "dlsym")]
#else
        [DllImport("libSystem.dylib", EntryPoint = "dlsym")]
#endif
        private static extern System.IntPtr FindSymbol(System.IntPtr handle, string name);
#endif

        [SetUp]
        public void SetUp()
        {
            GameObject go = new GameObject();
            _animatedImage = go.AddComponent<AnimatedImage>();

            _lottieAnimation = Resources.Load("body_movin") as TextAsset;
            Assert.NotNull(_lottieAnimation);
        }

        [TearDown]
        public void TearDown()
        {
            GameObject.Destroy(_animatedImage.gameObject);
        }

        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.OpenGLES2, true)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3, true)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore, true)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Vulkan, false)]
        public void UnityOwnedOpenGLUploadSelection(
            UnityEngine.Rendering.GraphicsDeviceType deviceType,
            bool expected)
        {
            MethodInfo method = typeof(LottieAnimation).GetMethod(
                "IsUnityOwnedOpenGLUploadDevice",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(method);
            Assert.AreEqual(expected, method.Invoke(null, new object[] { deviceType }));
        }

        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Direct3D11, ColorSpace.Linear, true)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Direct3D12, ColorSpace.Linear, true)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Metal, ColorSpace.Linear, true)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Direct3D11, ColorSpace.Gamma, false)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Direct3D12, ColorSpace.Gamma, false)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Metal, ColorSpace.Gamma, false)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.Vulkan, ColorSpace.Linear, false)]
        [TestCase(UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore, ColorSpace.Linear, false)]
        public void PluginOwnedTextureUsesSrgbFormatOnlyInLinearProjects(
            UnityEngine.Rendering.GraphicsDeviceType deviceType,
            ColorSpace colorSpace,
            bool expected)
        {
            Assert.AreEqual(expected, LottieAnimation.PrefersSrgbNativeTexture(deviceType, colorSpace));
        }

        [UnityTest]
        public IEnumerator CheckAwakeFunctionality()
        {
            yield return null;
            Assert.IsNotNull(_animatedImage.Transform);
        }

        [UnityTest]
        public IEnumerator CheckStartFunctionalityWithNoJsonAnimation()
        {
            yield return null;
            Assert.IsNull(_animatedImage.AnimationJson);
            Assert.IsNull(_animatedImage.RawImage);
        }

        [UnityTest]
        public IEnumerator CheckStartFunctionalityWithJsonAnimation()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            yield return null;
            Assert.IsNotNull(_animatedImage.RawImage);
            Assert.IsNotNull(_animatedImage.RawImage.texture);
            Assert.IsNull(_animatedImage.AnimationJson); // Because loaded not from serialized field.
        }

        [UnityTest]
        public IEnumerator CheckPlayFunctionality()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            _animatedImage.Play();
            yield return null;
            Assert.IsTrue(_animatedImage.LottieAnimation.IsPlaying);
        }

        [UnityTest]
        public IEnumerator PlaybackCompletesAsyncFrames()
        {
            SetField(_animatedImage, "_pauseIfCulled", false);
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 64, 64);
            _animatedImage.LottieAnimation.Play();
            int initialFrame = _animatedImage.LottieAnimation.CurrentFrame;
            IEnumerator playback = InvokeCoroutine(_animatedImage, "RenderLottieAnimationCoroutine");
            Assert.IsTrue(playback.MoveNext());
            float deadline = Time.realtimeSinceStartup + 5f;

            while ((_animatedImage.LottieAnimation.CurrentFrame == initialFrame ||
                    _animatedImage.LottieAnimation.AsyncDrawPending) &&
                   Time.realtimeSinceStartup < deadline)
            {
                if (!_animatedImage.LottieAnimation.AsyncDrawPending)
                {
                    SetAnimationField(_animatedImage.LottieAnimation, "_timeSinceLastRenderCall", 0.04f);
                }
                Assert.IsTrue(playback.MoveNext());
                yield return null;
            }

            Assert.AreNotEqual(initialFrame, _animatedImage.LottieAnimation.CurrentFrame);
            Assert.IsFalse(_animatedImage.LottieAnimation.AsyncDrawPending);
            Assert.IsTrue(HasVisibleOutputPixel(_animatedImage.LottieAnimation.OutputTexture));
        }

        [UnityTest]
        public IEnumerator CheckStopFunctionality()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            _animatedImage.Play();
            yield return null;
            _animatedImage.Stop();
            yield return null;
            Assert.IsFalse(_animatedImage.LottieAnimation.IsPlaying);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NonLoopingPlaybackCompletesOnceWhenItSkipsPastTheLastFrame(bool holdLastFrame)
        {
            SetField(_animatedImage, "_loop", false);
            SetField(_animatedImage, "_stopOnLastFrame", holdLastFrame);
            SetField(_animatedImage, "_pauseIfCulled", false);
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            var animation = _animatedImage.Animation;
            var events = new List<string>();
            _animatedImage.Completed.AddListener(image =>
            {
                Assert.AreSame(_animatedImage, image);
                Assert.IsFalse(animation.IsPlaying);
                Assert.AreEqual(holdLastFrame ? animation.TotalFramesCount - 1 : 0, animation.CurrentFrame);
                events.Add("completed");
            });
            _animatedImage.Stopped.AddListener(_ => events.Add("stopped"));

            animation.Play();
            SetAnimationField(animation, "_timeSinceLastRenderCall", (float)(animation.DurationSeconds * 3));
            animation.UpdateAsync(0f);
            animation.UpdateAsync(0f);
            CollectionAssert.AreEqual(new[] { "completed", "stopped" }, events);

            animation.Play();
            Assert.AreEqual(0, animation.CurrentFrame);
            _animatedImage.Stop();
            CollectionAssert.AreEqual(new[] { "completed", "stopped", "stopped" }, events);
        }

        [Test]
        public void TogglePlayNotifiesPauseAndResumeWithoutAdvancingTheFrame()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            var animation = _animatedImage.Animation;
            var events = new List<string>();
            _animatedImage.Started.AddListener(_ => events.Add("started"));
            _animatedImage.Paused.AddListener(_ => events.Add("paused"));
            _animatedImage.Resumed.AddListener(_ => events.Add("resumed"));

            animation.Play();
            animation.DrawOneFrame(5);
            animation.TogglePlay();
            Assert.IsFalse(animation.IsPlaying);
            animation.TogglePlay();
            Assert.IsTrue(animation.IsPlaying);
            Assert.AreEqual(5, animation.CurrentFrame);
            CollectionAssert.AreEqual(new[] { "started", "paused", "started", "resumed" }, events);
        }

        [Test]
        public void PlaybackReportsSkippedMarkersAndAllLoopCrossings()
        {
            const string json = "{\"v\":\"5.7.0\",\"w\":16,\"h\":16,\"fr\":30,\"ip\":0,\"op\":12,\"layers\":[]," +
                "\"markers\":[{\"cm\":\"late\",\"tm\":8,\"dr\":0},{\"cm\":\"early\",\"tm\":2,\"dr\":0}]}";
            SetField(_animatedImage, "_pauseIfCulled", false);
            _animatedImage.LoadFromAnimationJson(json, 16, 16);
            var animation = _animatedImage.Animation;
            var events = new List<string>();
            _animatedImage.MarkerReached.AddListener((marker, count) => events.Add(marker + ":" + count));
            _animatedImage.LoopCompleted.AddListener(count => events.Add("loops:" + count));

            animation.Play();
            animation.DrawOneFrame(4);
            int framesToAdvance = (int)(animation.TotalFramesCount * 2 + 1);
            SetAnimationField(animation, "_timeSinceLastRenderCall", framesToAdvance / 30f);
            animation.Update(0f);

            CollectionAssert.AreEqual(new[] { "late:2", "early:2", "loops:2" }, events);
            Assert.AreEqual(5, animation.CurrentFrame);
        }

        [Test]
        public void ManagedFramesAreReportedOnlyAfterDrawingOrCollectingTheResult()
        {
            using (var animation = LottieAnimation.LoadFromJsonData(_lottieAnimation.text, "", 32, 32,
                new LottieAnimationOptions { UseManagedTextureUpload = true }))
            {
                var frames = new List<int>();
                animation.FramePresented += (_, frame) =>
                {
                    Assert.IsTrue(HasVisibleOutputPixel(animation.OutputTexture));
                    frames.Add(frame);
                };
                animation.DrawOneFrame(2);
                animation.DrawOneFrameAsyncPrepare(3);
                CollectionAssert.AreEqual(new[] { 2 }, frames);
                animation.DrawOneFrameAsyncGetResult();
                animation.DrawOneFrameAsyncGetResult();
                CollectionAssert.AreEqual(new[] { 2, 3 }, frames);
            }
        }

        [UnityTest]
        public IEnumerator NativeFramePresentationReportsTheUploadedFrame()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            var animation = _animatedImage.Animation;
            if (animation.TextureUploadBackend == LottieTextureUploadBackend.ManagedTextureUpload ||
                animation.TextureUploadBackend == LottieTextureUploadBackend.WebGLManagedTextureUpload ||
                animation.TextureUploadBackend == LottieTextureUploadBackend.WebGLShaderConversion)
                Assert.Ignore("This test requires a native texture upload backend.");

            var frames = new List<int>();
            _animatedImage.FramePresented.AddListener(frame => frames.Add(frame));
            animation.DrawOneFrame(2);
            animation.DrawOneFrame(5);
            Assert.IsEmpty(frames);

            float deadline = Time.realtimeSinceStartup + 5f;
            while (!frames.Contains(5) && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.IsNotEmpty(frames);
            Assert.AreEqual(5, frames[frames.Count - 1]);
            Assert.IsTrue(HasVisibleOutputPixel(animation.OutputTexture));
            int count = frames.Count;
            yield return null;
            yield return null;
            Assert.AreEqual(count, frames.Count);
        }

        [UnityTest]
        public IEnumerator CheckTextureDimensions()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            yield return null;
            Assert.AreEqual(32, _animatedImage.LottieAnimation.Texture.width);
            Assert.AreEqual(32, _animatedImage.LottieAnimation.Texture.height);
        }

        [UnityTest]
        public IEnumerator CheckDisposeFunctionality()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            yield return null;
            _animatedImage.DisposeLottieAnimation();
            Assert.IsNull(_animatedImage.LottieAnimation);
        }

        [UnityTest]
        public IEnumerator ManagedTextureUploadRendersAVisibleFrame()
        {
            LottieAnimation animation = LottieAnimation.LoadFromJsonData(
                _lottieAnimation.text,
                string.Empty,
                64,
                64,
                new LottieAnimationOptions
                {
                    UseManagedTextureUpload = true
                });

            try
            {
                Assert.AreEqual(LottieTextureUploadBackend.ManagedTextureUpload, animation.TextureUploadBackend);
                Assert.AreSame(animation.Texture, animation.OutputTexture);

                animation.DrawOneFrame(1);
                yield return null;

                Color32[] pixels = animation.Texture.GetPixels32();
                bool hasVisiblePixel = false;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a > 8)
                    {
                        hasVisiblePixel = true;
                        break;
                    }
                }
                Assert.IsTrue(hasVisiblePixel, "Managed texture upload produced a fully transparent frame.");
            }
            finally
            {
                animation.Dispose();
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [UnityTest]
        public IEnumerator NativeWebGLUploadRendersAVisibleFrame()
        {
            LottieAnimation animation = LottieAnimation.LoadFromJsonData(
                _lottieAnimation.text,
                string.Empty,
                64,
                64);

            try
            {
                Assert.AreEqual(LottieTextureUploadBackend.NativeWebGL, animation.TextureUploadBackend,
                    "The WebGL runtime test requires the native Unity-owned texture upload path.");

                animation.DrawOneFrame(1);
                yield return null;

                Assert.IsTrue(HasVisibleOutputPixel(animation.OutputTexture),
                    "Native WebGL upload produced a fully transparent frame.");
            }
            finally
            {
                animation.Dispose();
            }
        }
#endif

        [UnityTest]
        public IEnumerator RepeatedManagedAsyncPrepareAndResultAdvancesFramesAndPresentsPixels()
        {
            LottieAnimation animation = LottieAnimation.LoadFromJsonData(
                _lottieAnimation.text,
                string.Empty,
                128,
                128,
                new LottieAnimationOptions
                {
                    UseManagedTextureUpload = true
                });

            try
            {
                int[] frames = { 1, 5, 10 };
                for (int i = 0; i < frames.Length; i++)
                {
                    animation.DrawOneFrameAsyncPrepare(frames[i]);
                    animation.DrawOneFrameAsyncGetResult();

                    Assert.AreEqual(frames[i], animation.CurrentFrame);
                    Assert.IsTrue(
                        HasVisibleOutputPixel(animation.OutputTexture),
                        $"Managed async frame {frames[i]} was not presented to the output texture.");
                    yield return null;
                }
            }
            finally
            {
                animation.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator SynchronousDrawCompletesPendingAsyncFrameFirst()
        {
            LottieAnimation animation = LottieAnimation.LoadFromJsonData(
                _lottieAnimation.text,
                string.Empty,
                64,
                64,
                new LottieAnimationOptions
                {
                    UseManagedTextureUpload = true
                });

            try
            {
                animation.DrawOneFrameAsyncPrepare(2);
                Assert.IsTrue(animation.AsyncDrawPending);

                animation.DrawOneFrame(3);

                Assert.IsFalse(animation.AsyncDrawPending);
                Assert.AreEqual(3, animation.CurrentFrame);
                Assert.IsTrue(HasVisibleOutputPixel(animation.OutputTexture));
                yield return null;
            }
            finally
            {
                animation.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator AnimatedImageBindsItsOutputTexture()
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            yield return null;

            Assert.AreSame(
                _animatedImage.LottieAnimation.OutputTexture,
                _animatedImage.RawImage.texture);
        }

#if UNITY_IOS || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        [Test]
        public void NativeTextureIsReleasedAfterUnityConsumesIt([Values] NativeTextureRelease release)
        {
            if (!SystemInfo.graphicsMultiThreaded)
            {
                Assert.Ignore("Unity consumes the texture immediately without a render thread.");
            }

            // usleep matches the plugin event signature, so the event ID is the stall in microseconds.
            const int stallMilliseconds = 500;
            var searchAllImages = new System.IntPtr(-2);
            System.IntPtr stallRenderThread = FindSymbol(searchAllImages, "usleep");
            Assert.AreNotEqual(System.IntPtr.Zero, stallRenderThread);

            var sinceStall = System.Diagnostics.Stopwatch.StartNew();
            GL.IssuePluginEvent(stallRenderThread, stallMilliseconds * 1000);
            LottieAnimation animation = LottieAnimation.LoadFromJsonData(_lottieAnimation.text, string.Empty, 32, 32);
            try
            {
                Assert.AreEqual(LottieTextureUploadBackend.NativeExternalTexture, animation.TextureUploadBackend);
                Assert.Less(sinceStall.ElapsedMilliseconds, stallMilliseconds, "Creation must finish during the stall.");

                switch (release)
                {
                    case NativeTextureRelease.DisposeAfterTextureDestroyed:
                        Object.DestroyImmediate(animation.OutputTexture);
                        animation.Dispose();
                        break;
                    case NativeTextureRelease.ManagedFallback:
                        LogAssert.Expect(LogType.Warning, "[LottiePlugin] Native texture upload unavailable (test); using Texture2D.Apply fallback");
                        animation.RecoverFromNativeUploadFailure("test");
                        break;
                    default:
                        animation.Dispose();
                        break;
                }

                Assert.GreaterOrEqual(sinceStall.ElapsedMilliseconds, stallMilliseconds,
                    "The native texture was released while Unity could still read its pointer.");
            }
            finally
            {
                animation.Dispose();
            }
        }
#endif

#if !(UNITY_WEBGL && !UNITY_EDITOR)
        [TestCase(false)]
        [TestCase(true)]
        public void LateUploadRecoveryRendersCurrentFrameAndPreservesImageBinding(bool useExternalTexture)
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            var animation = _animatedImage.Animation;
            animation.DrawOneFrame(5);
            animation.Pause();
            Texture previous = animation.OutputTexture;
            if (useExternalTexture) _animatedImage.RawImage.texture = Texture2D.whiteTexture;

            LogAssert.Expect(LogType.Warning, "[LottiePlugin] Native texture upload unavailable (test); using Texture2D.Apply fallback");
            animation.RecoverFromNativeUploadFailure("test");

            Assert.AreNotSame(previous, animation.OutputTexture);
            Assert.AreEqual(LottieTextureUploadBackend.ManagedTextureUpload, animation.TextureUploadBackend);
            Assert.AreSame(useExternalTexture ? Texture2D.whiteTexture : animation.OutputTexture, _animatedImage.RawImage.texture);
            Assert.AreEqual(5, animation.CurrentFrame);
            Assert.IsFalse(animation.IsPlaying);
            AssertManagedTextureMatchesCpuFrame(animation, 5);

            _animatedImage.DisposeLottieAnimation();
            Assert.AreSame(useExternalTexture ? Texture2D.whiteTexture : null, _animatedImage.RawImage.texture);
        }
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        [TestCase(false)]
        [TestCase(true)]
        public void LostAndroidRenderTargetResubmitsTheRequestedFrame(bool asynchronous)
        {
            _animatedImage.LoadFromAnimationJson(_lottieAnimation.text, 32, 32);
            var animation = _animatedImage.Animation;
            if (animation.TextureUploadBackend != LottieTextureUploadBackend.NativeVulkan &&
                animation.TextureUploadBackend != LottieTextureUploadBackend.NativeOpenGL)
                Assert.Ignore("This case requires an Android native upload backend.");

            var handleField = typeof(LottieAnimation).GetField("_animationWrapperIntPtr", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(handleField);
            var handle = (System.IntPtr)handleField.GetValue(animation);
            animation.LogLevel = LottieLogLevel.None;
            NativeBridge.LottieDestroyTexture(handle, animation.Texture.GetNativeTexturePtr());
            LogAssert.Expect(LogType.Warning, "[LottiePlugin] Native texture upload unavailable (native render target unavailable); using Texture2D.Apply fallback");

            if (asynchronous)
            {
                animation.DrawOneFrameAsyncPrepare(5);
                Assert.IsTrue(animation.AsyncDrawPending);
                animation.DrawOneFrameAsyncGetResult();
            }
            else animation.DrawOneFrame(5);

            Assert.AreEqual(5, animation.CurrentFrame);
            Assert.IsFalse(animation.AsyncDrawPending);
            Assert.AreEqual(LottieTextureUploadBackend.ManagedTextureUpload, animation.TextureUploadBackend);
            Assert.AreSame(animation.OutputTexture, _animatedImage.RawImage.texture);
            AssertManagedTextureMatchesCpuFrame(animation, 5);
        }
#endif

        private void AssertManagedTextureMatchesCpuFrame(LottieAnimation animation, int frame)
        {
            Texture2D texture = animation.Texture;
            using (var cpu = LottieCpuRasterizer.LoadFromJsonData(_lottieAnimation.text, "", texture.width, texture.height))
            using (var pixels = new NativeArray<byte>(cpu.ByteCount, Allocator.Temp))
            {
                cpu.RenderFrame(frame, pixels);
                CollectionAssert.AreEqual(pixels.ToArray(), texture.GetRawTextureData<byte>().ToArray());
            }
        }

        private static bool HasVisibleOutputPixel(Texture texture)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture renderTexture = RenderTexture.GetTemporary(
                texture.width,
                texture.height,
                0,
                RenderTextureFormat.ARGB32);
            Texture2D readback = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, renderTexture);
                RenderTexture.active = renderTexture;
                readback.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                readback.Apply();

                Color32[] pixels = readback.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a > 8)
                    {
                        return true;
                    }
                }

                return false;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(renderTexture);
                Object.DestroyImmediate(readback);
            }
        }

        private static void SetField<T>(AnimatedImage image, string fieldName, T value)
        {
            FieldInfo field = typeof(AnimatedImage).GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, $"Could not find AnimatedImage.{fieldName}.");
            field.SetValue(image, value);
        }

        private static void SetAnimationField<T>(LottieAnimation animation, string fieldName, T value)
        {
            FieldInfo field = typeof(LottieAnimation).GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, $"Could not find LottieAnimation.{fieldName}.");
            field.SetValue(animation, value);
        }

        private static IEnumerator InvokeCoroutine(AnimatedImage image, string methodName)
        {
            MethodInfo method = typeof(AnimatedImage).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method, $"Could not find AnimatedImage.{methodName}.");
            return (IEnumerator)method.Invoke(image, null);
        }
    }
}
