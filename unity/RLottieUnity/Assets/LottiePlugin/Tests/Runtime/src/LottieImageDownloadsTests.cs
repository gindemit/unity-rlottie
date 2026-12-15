using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace LottiePlugin.Tests.Runtime
{
    public class LottieImageDownloadsTests
    {
        private const string GreenPng =
            "iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAYAAAAf8/9hAAAAFklEQVR4nGNg+E8hHDVg1IBRA4aLAQAxtf4QMNSIagAAAABJRU5ErkJggg==";

        [UnityTest]
        public IEnumerator AsyncProviderCanMapAnAbsoluteExportPathById()
        {
            const string assets = "{\"id\":\"pipe\",\"w\":16,\"h\":16,\"u\":\"D:/Export/\",\"p\":\"pipe.png\",\"e\":0}";
            var pendingImage = new TaskCompletionSource<byte[]>();

            var preparation = LottieImageDownloads.PrepareAsync(Document(assets), (image, cancellationToken) =>
            {
                Assert.AreEqual("pipe", image.Id);
                Assert.AreEqual("D:/Export/", image.Directory);
                Assert.AreEqual("pipe.png", image.FileName);
                return pendingImage.Task;
            });

            Assert.IsFalse(preparation.IsCompleted);
            pendingImage.SetResult(Convert.FromBase64String(GreenPng));
            while (!preparation.IsCompleted) yield return null;

            string json = preparation.GetAwaiter().GetResult();
            StringAssert.Contains("data:image/png;base64," + GreenPng, json);
            Assert.IsEmpty(LottieImageAssets.GetExternalImages(json));
        }

        [Test]
        public void EmbeddedJsonRetainsItsIdentityWithoutProviderCalls()
        {
            string json = Document(
                "{\"id\":\"pipe\",\"w\":16,\"h\":16,\"u\":\"\",\"p\":\"data:image/png;base64," + GreenPng + "\",\"e\":1}");

            var result = LottieImageDownloads.PrepareAsync(json, (_, __) =>
                throw new AssertionException("Embedded images should skip the provider."));

            Assert.IsTrue(result.IsCompleted);
            Assert.AreSame(json, result.GetAwaiter().GetResult());
        }

        [UnityTest]
        public IEnumerator CancellationStopsBeforeResolvingTheNextAsset()
        {
            const string assets =
                "{\"id\":\"first\",\"w\":16,\"h\":16,\"u\":\"\",\"p\":\"a.png\",\"e\":0}," +
                "{\"id\":\"second\",\"w\":16,\"h\":16,\"u\":\"\",\"p\":\"b.png\",\"e\":0}";
            using (var cancellation = new CancellationTokenSource())
            {
                var pendingImage = new TaskCompletionSource<byte[]>();
                int requests = 0;
                var preparation = LottieImageDownloads.PrepareAsync(Document(assets), (_, token) =>
                {
                    Assert.AreEqual(cancellation.Token, token);
                    requests++;
                    return pendingImage.Task;
                }, cancellation.Token);

                Assert.AreEqual(1, requests);
                cancellation.Cancel();
                pendingImage.SetResult(Convert.FromBase64String(GreenPng));
                while (!preparation.IsCompleted) yield return null;

                Assert.IsTrue(preparation.IsCanceled);
                Assert.AreEqual(1, requests);
            }
        }

        [Test]
        public void InvalidImageStopsResolutionBeforeTheNextRequest()
        {
            const string assets = "{\"id\":\"first\",\"p\":\"a.png\"},{\"id\":\"second\",\"p\":\"b.png\"}";
            int requests = 0;
            var preparation = LottieImageDownloads.PrepareAsync(Document(assets), (_, __) =>
            {
                requests++;
                return Task.FromResult(new byte[] { 1, 2, 3 });
            });

            var error = Assert.Throws<NotSupportedException>(() => preparation.GetAwaiter().GetResult());
            StringAssert.Contains("first", error.Message);
            Assert.AreEqual(1, requests);
        }

        [Test]
        public void CancellationTakesPriorityOverInvalidProviderBytes()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var preparation = LottieImageDownloads.PrepareAsync(Document("{\"id\":\"first\",\"p\":\"a.png\"}"),
                    (_, __) =>
                    {
                        cancellation.Cancel();
                        return Task.FromResult<byte[]>(null);
                    }, cancellation.Token);
                Assert.IsTrue(preparation.IsCanceled);
            }
        }

        [Test]
        public void UnsupportedUrlFailsBeforeTransport()
        {
            var preparation = LottieImageDownloads.LoadAsync("ftp://example.invalid/a.json");
            Assert.IsTrue(preparation.IsCompleted);
            var error = Assert.Throws<NotSupportedException>(() => preparation.GetAwaiter().GetResult());
            StringAssert.Contains("HTTP(S)", error.Message);
        }

        private static string Document(string assets) =>
            "{\"v\":\"5.7.4\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":16,\"h\":16,\"layers\":[],\"assets\":[" +
            assets + "]}";
    }
}
