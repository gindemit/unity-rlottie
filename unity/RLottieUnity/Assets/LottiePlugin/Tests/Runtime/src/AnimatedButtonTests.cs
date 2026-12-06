using System.Collections;
using System.Reflection;
using LottiePlugin.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LottiePlugin.Tests.Runtime
{
    public class AnimatedButtonTests
    {
        private GameObject _gameObject;

        [TearDown]
        public void TearDown()
        {
            if (_gameObject != null)
            {
                Object.DestroyImmediate(_gameObject);
            }
        }

        [UnityTest]
        public IEnumerator IncompleteButtonCanStartResetAndReceiveInput()
        {
            _gameObject = new GameObject("IncompleteAnimatedButton");
            AnimatedButton button = _gameObject.AddComponent<AnimatedButton>();
            SetField(button, "_animationJson", Resources.Load<TextAsset>("body_movin"));
            yield return null;

            Assert.IsNull(button.Animation);
            Assert.DoesNotThrow(() => button.ResetState());
            Assert.DoesNotThrow(() => button.OnSubmit(null));

            SetField(button, "_rawImage", _gameObject.AddComponent<RawImage>());
            SetField(button, "_textureWidth", 0u);
            SetField(button, "_textureHeight", 32u);
            SetField(button, "_states", new AnimatedButton.State[0]);
            Assert.NotNull(button.CreateIfNeededAndReturnLottieAnimation());
            Assert.AreEqual(128, button.Animation.OutputTexture.width);
            Assert.AreEqual(32, button.Animation.OutputTexture.height);
            Assert.DoesNotThrow(() => button.ResetState());
            Assert.DoesNotThrow(() => button.OnSubmit(null));
        }

        [UnityTest]
        public IEnumerator AnimatedButtonBindsItsOutputTexture()
        {
            TextAsset animationJson = Resources.Load<TextAsset>("body_movin");
            Assert.NotNull(animationJson);

            _gameObject = new GameObject("AnimatedButtonTest");
            RawImage rawImage = _gameObject.AddComponent<RawImage>();
            AnimatedButton button = _gameObject.AddComponent<AnimatedButton>();
            SetField(button, "_animationJson", animationJson);
            SetField(button, "_rawImage", rawImage);
            SetField(button, "_textureWidth", 32u);
            SetField(button, "_textureHeight", 32u);
            SetField(button, "_states", new[]
            {
                new AnimatedButton.State { Name = "Default", FrameNumber = 0 }
            });

            yield return null;

            Assert.NotNull(button.Animation);
            Assert.AreSame(button.Animation.OutputTexture, rawImage.texture);
        }

        [UnityTest]
        public IEnumerator AnimatedButtonCompletesFinalAsyncFrame()
        {
            TextAsset animationJson = Resources.Load<TextAsset>("body_movin");
            Assert.NotNull(animationJson);

            _gameObject = new GameObject("AnimatedButtonAsyncTest");
            RawImage rawImage = _gameObject.AddComponent<RawImage>();
            AnimatedButton button = _gameObject.AddComponent<AnimatedButton>();
            SetField(button, "_animationJson", animationJson);
            SetField(button, "_rawImage", rawImage);
            SetField(button, "_textureWidth", 64u);
            SetField(button, "_textureHeight", 64u);
            SetField(button, "_pauseIfCulled", false);
            SetField(button, "_animationSpeed", 0f);
            SetField(button, "_states", new[]
            {
                new AnimatedButton.State { Name = "Default", FrameNumber = 0 },
                new AnimatedButton.State { Name = "Pressed", FrameNumber = 5 }
            });

            yield return null;
            SetField(button, "_currentStateIndex", 1);
            IEnumerator animation = InvokeCoroutine(button, "AnimateToNextState");
            Assert.IsTrue(animation.MoveNext());
            Assert.IsTrue(animation.MoveNext(), "A tick at frame zero must keep the transition running.");
            Assert.AreEqual(0, button.Animation.CurrentFrame);

            float deadline = Time.realtimeSinceStartup + 5f;
            bool completed = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (!button.Animation.AsyncDrawPending)
                {
                    SetAnimationField(button.Animation, "_timeSinceLastRenderCall", 0.04f);
                }
                if (!animation.MoveNext())
                {
                    completed = true;
                    break;
                }
                yield return null;
            }

            Assert.IsTrue(completed, "AnimatedButton did not finish its async state transition.");
            Assert.GreaterOrEqual(button.Animation.CurrentFrame, 5);
            Assert.IsFalse(button.Animation.AsyncDrawPending);
            Assert.AreSame(button.Animation.OutputTexture, rawImage.texture);

            SetField(button, "_currentStateIndex", 0);
            IEnumerator reset = InvokeCoroutine(button, "AnimateToNextState");
            Assert.IsTrue(reset.MoveNext());
            SetAnimationField(button.Animation, "_timeSinceLastRenderCall", (float)(button.Animation.DurationSeconds * 2));
            deadline = Time.realtimeSinceStartup + 5f;
            while (reset.MoveNext())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
            Assert.AreEqual(0, button.Animation.CurrentFrame);
            Assert.IsFalse(button.Animation.IsPlaying);
        }

#if !(UNITY_WEBGL && !UNITY_EDITOR)
        [TestCase(false)]
        [TestCase(true)]
        public void LateUploadRecoveryPreservesButtonBinding(bool useExternalTexture)
        {
            _gameObject = new GameObject("RecoveringAnimatedButton");
            RawImage rawImage = _gameObject.AddComponent<RawImage>();
            AnimatedButton button = _gameObject.AddComponent<AnimatedButton>();
            SetField(button, "_animationJson", Resources.Load<TextAsset>("body_movin"));
            SetField(button, "_rawImage", rawImage);
            SetField(button, "_textureWidth", 32u);
            SetField(button, "_textureHeight", 32u);
            LottieAnimation animation = button.CreateIfNeededAndReturnLottieAnimation();
            Texture previous = rawImage.texture;
            if (useExternalTexture) rawImage.texture = Texture2D.whiteTexture;

            LogAssert.Expect(LogType.Warning, "[LottiePlugin] Native texture upload unavailable (test); using Texture2D.Apply fallback");
            animation.RecoverFromNativeUploadFailure("test");

            Assert.AreNotSame(previous, animation.OutputTexture);
            Assert.AreSame(useExternalTexture ? Texture2D.whiteTexture : animation.OutputTexture, rawImage.texture);
            button.DisposeLottieAnimation();
            Assert.AreSame(useExternalTexture ? Texture2D.whiteTexture : null, rawImage.texture);
        }
#endif

        private static void SetField<T>(AnimatedButton button, string fieldName, T value)
        {
            FieldInfo field = typeof(AnimatedButton).GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, $"Could not find AnimatedButton.{fieldName}.");
            field.SetValue(button, value);
        }

        private static void SetAnimationField<T>(LottieAnimation animation, string fieldName, T value)
        {
            FieldInfo field = typeof(LottieAnimation).GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, $"Could not find LottieAnimation.{fieldName}.");
            field.SetValue(animation, value);
        }

        private static IEnumerator InvokeCoroutine(AnimatedButton button, string methodName)
        {
            MethodInfo method = typeof(AnimatedButton).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method, $"Could not find AnimatedButton.{methodName}.");
            return (IEnumerator)method.Invoke(button, null);
        }
    }
}
