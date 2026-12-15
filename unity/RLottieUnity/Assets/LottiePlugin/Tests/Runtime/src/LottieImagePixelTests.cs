using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.TestTools;

namespace LottiePlugin.Tests.Runtime
{
    public sealed class LottieImagePixelTests
    {
        private const int Size = 16;
        private const string GreenPng =
            "iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAYAAAAf8/9hAAAAFklEQVR4nGNg+E8hHDVg1IBRA4aLAQAxtf4QMNSIagAAAABJRU5ErkJggg==";

        // Uniform RGB (18, 203, 65), encoded as JPEG.
        private const string GreenJpeg =
            "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMU" +
            "FRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQU" +
            "FBQUFBQUFBT/wAARCAAQABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUF" +
            "BAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVW" +
            "V1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi" +
            "4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAEC" +
            "AxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVm" +
            "Z2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq" +
            "8vP09fb3+Pn6/9oADAMBAAIRAxEAPwC3RRRX40fxOf/Z";

        [TestCase(24576)]
        [TestCase(24577)]
        [TestCase(24578)]
        public void LargeJpegEmbeddingMatchesWholeFileBase64(int length)
        {
            // Insert a JPEG comment to exercise full chunks and both padding lengths.
            byte[] original = Convert.FromBase64String(GreenJpeg);
            byte[] jpeg = new byte[length];
            int commentLength = length - original.Length - 2;
            jpeg[0] = 0xff;
            jpeg[1] = 0xd8;
            jpeg[2] = 0xff;
            jpeg[3] = 0xfe;
            jpeg[4] = (byte)(commentLength >> 8);
            jpeg[5] = (byte)(commentLength & 255);
            Array.Copy(original, 2, jpeg, 4 + commentLength, original.Length - 2);

            string expected = Animation(string.Empty, "data:image/jpeg;base64," + Convert.ToBase64String(jpeg), 1);
            string actual = LottieImageAssets.Prepare(Animation("images/", "large.jpg"), _ => jpeg);
            Assert.AreEqual(expected, actual);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void JpegRendersExpectedPixels(bool alreadyEmbedded)
        {
            string dataUri = "data:image/jpeg;base64," + GreenJpeg;
            string json = alreadyEmbedded
                ? Animation(string.Empty, dataUri, 1)
                : LottieImageAssets.Prepare(Animation("images/", "test.jpg"),
                    image => Convert.FromBase64String(GreenJpeg));

            StringAssert.Contains(dataUri, json);
            using (var rasterizer = LottieCpuRasterizer.LoadFromJsonData(json, string.Empty, Size, Size))
            using (var pixels = new NativeArray<byte>(rasterizer.ByteCount, Allocator.Temp))
            {
                rasterizer.RenderMarkerFrame("image", 0, pixels);
                int center = (Size / 2 * Size + Size / 2) * 4;
                Assert.That(pixels[center], Is.EqualTo(65).Within(3), "Blue");
                Assert.That(pixels[center + 1], Is.EqualTo(203).Within(3), "Green");
                Assert.That(pixels[center + 2], Is.EqualTo(18).Within(3), "Red");
                AssertOpaqueImageAlpha(pixels[center + 3]);
            }
        }

#if !UNITY_WEBGL || UNITY_EDITOR || LOTTIE_PARALLEL_PREPARATION
        [UnityTest]
        public IEnumerator ParallelCacheRendersPngFromAnExternalFile()
        {
            string directory = NewTemporaryDirectory();
            string path = Path.Combine(directory, "green.png");
            try
            {
                File.WriteAllBytes(path, Convert.FromBase64String(GreenPng));
                var options = new LottieFrameCacheOptions
                {
                    Width = Size,
                    Height = Size,
                    Preparation = LottieFramePreparation.Parallel,
                    MakeNoLongerReadable = false,
                    AlphaMode = LottieAlphaMode.StraightRgba,
                    Clips = new[] { new LottieClipSampling("image", 30, false, true) }
                };
                using (var pool = new LottieFramePreparationPool())
                using (var cache = new LottieFrameCache(Animation(string.Empty, "green.png"), directory, options, pool))
                {
                    File.Delete(path);
                    float deadline = Time.realtimeSinceStartup + 15f;
                    while (!cache.WarmStep(2) && Time.realtimeSinceStartup < deadline)
                        yield return null;

                    Assert.IsTrue(cache.Ready, "The image frame cache timed out.");
                    Assert.IsFalse(cache.FellBack);
                    Assert.AreEqual(cache.CachedFrameCount, cache.ParallelFrameCount);
                    Color32 center = cache.Sample("image", 0).GetPixels32()[(Size / 2) * Size + Size / 2];
                    Assert.AreEqual(0, center.r, "Red");
                    Assert.AreEqual(255, center.g, "Green");
                    Assert.AreEqual(0, center.b, "Blue");
                    AssertOpaqueImageAlpha(center.a);
                }
            }
            finally
            {
                File.Delete(path);
                Directory.Delete(directory);
            }
        }
#endif

        [Test]
        public void MissingLocalImageNamesIdAndExpectedFile()
        {
            string directory = NewTemporaryDirectory();
            string jsonPath = Path.Combine(directory, "animation.json");
            try
            {
                File.WriteAllText(jsonPath, Animation(string.Empty, "missing.png"));
                var error = Assert.Throws<FileNotFoundException>(
                    () => LottieAnimation.LoadFromJsonFile(jsonPath, Size, Size));
                Assert.That(error.Message, Does.Contain("pixel").And.Contain("missing.png"));
                Assert.That(error.FileName, Is.EqualTo(Path.GetFullPath(Path.Combine(directory, "missing.png"))));
            }
            finally
            {
                File.Delete(jsonPath);
                Directory.Delete(directory);
            }
        }

        [Test]
        public void UnsupportedResolverBytesNameTheImageAndSupportedFormats()
        {
            byte[] gifHeader = { 71, 73, 70, 56, 57, 97 };
            var error = Assert.Throws<NotSupportedException>(() =>
                LottieImageAssets.Prepare(Animation(string.Empty, "renamed.png"), _ => gifHeader));
            Assert.That(error.Message, Does.Contain("pixel").And.Contain("PNG or JPEG"));
        }

        private static string NewTemporaryDirectory()
        {
            string directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void AssertOpaqueImageAlpha(byte alpha)
        {
            // rlottie can produce 253 for fully opaque image layers on arm64.
            Assert.That(alpha, Is.InRange(253, 255), "Alpha");
        }

        private static string Animation(string directory, string file, int embedded = 0)
        {
            return "{\"v\":\"5.7.4\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":16,\"h\":16," +
                "\"assets\":[{\"id\":\"pixel\",\"w\":16,\"h\":16,\"u\":\"" + directory +
                "\",\"p\":\"" + file + "\",\"e\":" + embedded + "}]," +
                "\"markers\":[{\"cm\":\"image\",\"tm\":0,\"dr\":2}]," +
                "\"layers\":[{\"ty\":2,\"refId\":\"pixel\",\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"a\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[100,100]}}}]}";
        }
    }
}
