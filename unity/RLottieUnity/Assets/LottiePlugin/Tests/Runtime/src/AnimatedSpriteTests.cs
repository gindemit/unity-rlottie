using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LottiePlugin.Tests.Runtime
{
    public class AnimatedSpriteTests
    {
        private const string AnimationJson = @"{
            ""v"":""5.7.4"", ""fr"":30, ""ip"":0, ""op"":30, ""w"":128, ""h"":128, ""assets"":[],
            ""layers"":[{
                ""ty"":4, ""ind"":1, ""nm"":""Color swatch"", ""ip"":0, ""op"":30, ""st"":0, ""sr"":1,
                ""ks"":{
                    ""o"":{""a"":0,""k"":100}, ""r"":{""a"":0,""k"":0}, ""p"":{""a"":0,""k"":[0,0,0]},
                    ""a"":{""a"":0,""k"":[0,0,0]}, ""s"":{""a"":0,""k"":[100,100,100]}
                },
                ""shapes"":[
                    {""ty"":""rc"", ""p"":{""a"":0,""k"":[64,64]}, ""s"":{""a"":0,""k"":[64,64]}, ""r"":{""a"":0,""k"":0}},
                    {""ty"":""fl"", ""c"":{""a"":1,""k"":[{""t"":0,""s"":[1,0,0,1],""h"":1},{""t"":15,""s"":[0,1,0,1],""h"":1}]},
                     ""o"":{""a"":0,""k"":25}, ""r"":1}
                ]
            }]
        }";

        [UnityTest]
        public IEnumerator ReloadReusesRendererAndRestoresOriginalSpriteOnDestroy()
        {
            var gameObject = new GameObject();
            var animated = gameObject.AddComponent<AnimatedSprite>();
            var renderer = gameObject.GetComponent<SpriteRenderer>();
            var texture = new Texture2D(8, 8);
            var original = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f);
            Material originalMaterial = renderer.sharedMaterial;
            renderer.sprite = original;
            renderer.sortingOrder = 4;

            try
            {
                animated.LoadFromAnimationJson(AnimationJson, 128, 128);
                Sprite first = renderer.sprite;
                Assert.AreSame(animated.Animation.OutputTexture, first.texture);
                Assert.False(animated.Animation.IsPlaying);

                animated.Play();
                Assert.True(animated.Animation.IsPlaying);
                animated.Pause();
                Assert.False(animated.Animation.IsPlaying);
                animated.Animation.DrawOneFrame(15);
                Assert.AreSame(first, renderer.sprite);
                animated.Stop();
                Assert.AreEqual(0, animated.Animation.CurrentFrame);

                animated.LoadFromAnimationJson(AnimationJson, 64, 32);
                Assert.AreEqual(new Vector2(64, 32), renderer.sprite.rect.size);
                Assert.AreEqual(4, renderer.sortingOrder);
                Assert.AreNotSame(first, renderer.sprite);
                Sprite last = renderer.sprite;
                yield return null;
                Assert.True(first == null);

                Object.Destroy(animated);
                yield return null;
                Assert.AreSame(original, renderer.sprite);
                Assert.AreSame(originalMaterial, renderer.sharedMaterial);
                Assert.True(last == null);
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(original);
                Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator BlendsPremultipliedPixelsAndRendererTint()
        {
            var gameObject = new GameObject();
            gameObject.layer = 30;
            var cameraObject = new GameObject();
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.orthographic = true;
            camera.orthographicSize = 0.64f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << gameObject.layer;
            var target = new RenderTexture(128, 128, 16, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            var readback = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            var animated = gameObject.AddComponent<AnimatedSprite>();
            var renderer = gameObject.GetComponent<SpriteRenderer>();

            try
            {
                animated.LoadFromAnimationJson(AnimationJson, 128, 128);
                yield return null;
                yield return null;

                Color original = ReadPixel(camera, readback, 64, 64);
                Assert.That(original.r, Is.EqualTo(ToDisplayValue(0.25f)).Within(0.04f));
                Assert.That(original.g, Is.LessThan(0.02f));
                Assert.That(ReadPixel(camera, readback, 1, 1).r, Is.LessThan(0.02f));

                Sprite sprite = renderer.sprite;
                animated.Animation.DrawOneFrame(15);
                renderer.color = new Color(1, 1, 1, 0.5f);
                yield return null;
                yield return null;

                Assert.AreSame(sprite, renderer.sprite);
                Color tinted = ReadPixel(camera, readback, 64, 64);
                Assert.That(tinted.r, Is.LessThan(0.02f));
                Assert.That(tinted.g, Is.EqualTo(ToDisplayValue(0.125f)).Within(0.04f));
            }
            finally
            {
                camera.targetTexture = null;
                Object.Destroy(gameObject);
                Object.Destroy(cameraObject);
                Object.Destroy(target);
                Object.Destroy(readback);
            }
        }

        private static float ToDisplayValue(float value)
        {
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? Mathf.LinearToGammaSpace(value) : value;
        }

        private static Color ReadPixel(Camera camera, Texture2D readback, int x, int y)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = camera.targetTexture;
                readback.ReadPixels(new Rect(0, 0, readback.width, readback.height), 0, 0);
                return readback.GetPixel(x, y);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }
    }
}
