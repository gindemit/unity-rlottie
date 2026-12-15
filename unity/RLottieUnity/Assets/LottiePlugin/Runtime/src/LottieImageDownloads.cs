using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace LottiePlugin
{
    /// <summary>Prepares self-contained animation JSON from separately stored images.</summary>
    public static class LottieImageDownloads
    {
        /// <summary>
        /// Resolves external image references with the supplied provider and embeds the returned bytes.
        /// Start on the Unity main thread when the provider uses Unity APIs.
        /// </summary>
        public static async Task<string> PrepareAsync(string json,
            Func<LottieImageReference, CancellationToken, Task<byte[]>> resolve,
            CancellationToken cancellationToken = default)
        {
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            cancellationToken.ThrowIfCancellationRequested();

            var slots = new LottieMarkerSet.ValidatedSource(json).ImageSlots;
            if (slots.Length == 0) return json;

            var resolved = new Dictionary<(string Id, string Directory, string FileName), byte[]>();
            foreach (var slot in slots)
            {
                var image = slot.Image;
                var key = (image.Id, image.Directory, image.FileName);
                if (resolved.ContainsKey(key)) continue;
                cancellationToken.ThrowIfCancellationRequested();
                byte[] bytes = await resolve(image, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                // Reject invalid bytes before starting any more downloads.
                LottieImageAssets.GetMediaType(image, bytes);
                resolved.Add(key, bytes);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return LottieImageAssets.Prepare(json, slots, image => resolved[(image.Id, image.Directory, image.FileName)]);
        }

        /// <summary>
        /// Loads an animation and its relative image URLs using UnityWebRequest.
        /// Call from the Unity main thread. Uses HTTP(S), native file URLs, or Android jar:file URLs.
        /// </summary>
        public static async Task<string> LoadAsync(string animationUrl,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string url = ValidateUrl(animationUrl);
            string urlWithoutQuery = RemoveQueryAndFragment(url);
            int lastSlash = urlWithoutQuery.LastIndexOf('/');
            if (lastSlash < 0 || lastSlash == urlWithoutQuery.Length - 1)
                throw new ArgumentException("Supply the URL of an animation file.", nameof(animationUrl));

            RequireUnityContext();
            string directoryUrl = urlWithoutQuery.Substring(0, lastSlash + 1);
            byte[] data = await DownloadAsync(url, "animation JSON", cancellationToken);
            string json;
            using (var stream = new MemoryStream(data, writable: false))
            using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                json = reader.ReadToEnd();

            var downloaded = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            return await PrepareAsync(json, async (image, token) =>
            {
                string path = image.RelativePath;
                if (downloaded.TryGetValue(path, out byte[] bytes)) return bytes;
                string imageUrl = directoryUrl + EncodeRelativePath(path);
                bytes = await DownloadAsync(imageUrl, $"image '{image.Id}'", token);
                downloaded.Add(path, bytes);
                return bytes;
            }, cancellationToken);
        }

        /// <summary>
        /// Loads from a path relative to StreamingAssets. Place the external image files beside the
        /// animation according to its image paths. Call from the Unity main thread.
        /// </summary>
        public static Task<string> LoadStreamingAssetAsync(string relativePath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireUnityContext();
            string encodedPath = EncodeRelativePath(relativePath);
            string root = Application.streamingAssetsPath;
            if (!IsSupportedUrl(root))
            {
                if (root.IndexOf("://", StringComparison.Ordinal) >= 0)
                    throw new NotSupportedException("Unity returned an unsupported StreamingAssets URL.");
                root = new Uri(Path.GetFullPath(root)).AbsoluteUri;
            }

            return LoadAsync(root.TrimEnd('/') + "/" + encodedPath, cancellationToken);
        }

        private static string ValidateUrl(string animationUrl)
        {
            if (string.IsNullOrWhiteSpace(animationUrl))
                throw new ArgumentException("An animation URL is required.", nameof(animationUrl));
            if (!IsSupportedUrl(animationUrl))
                throw new NotSupportedException(
                    "Supply an absolute HTTP(S), file, or Android jar:file animation URL.");
            if (IsAndroidJarUrl(animationUrl))
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return animationUrl;
#else
                throw new NotSupportedException("jar:file animation URLs require an Android player.");
#endif
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            if (animationUrl.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("WebGL needs an HTTP(S) animation URL. Use LoadStreamingAssetAsync for StreamingAssets.");
#endif
            return new Uri(animationUrl).AbsoluteUri;
        }

        private static bool IsSupportedUrl(string url)
        {
            if (IsAndroidJarUrl(url)) return true;
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri)) return false;
            // System.Uri also treats a bare absolute path as a file URI.
            return (uri.IsFile && url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) ||
                uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp;
        }

        private static bool IsAndroidJarUrl(string url)
        {
            return url != null && url.StartsWith("jar:file:", StringComparison.OrdinalIgnoreCase) &&
                url.IndexOf("!/", StringComparison.Ordinal) >= 0;
        }

        private static string EncodeRelativePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0)
                throw new ArgumentException("Supply a relative path using forward slashes.", nameof(path));

            string[] segments = path.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i].Length == 0 || segments[i] == "." || segments[i] == "..")
                    throw new ArgumentException("The relative path must remain inside its source directory.", nameof(path));
                segments[i] = Uri.EscapeDataString(segments[i]);
            }
            return string.Join("/", segments);
        }

        private static string RemoveQueryAndFragment(string url)
        {
            int query = url.IndexOf('?');
            int fragment = url.IndexOf('#');
            int end = query < 0 ? fragment : fragment < 0 ? query : Math.Min(query, fragment);
            return end < 0 ? url : url.Substring(0, end);
        }

        private static void RequireUnityContext()
        {
            if (SynchronizationContext.Current == null)
                throw new InvalidOperationException("Start Lottie image downloads on the Unity main thread.");
        }

        private static async Task<byte[]> DownloadAsync(string url, string resource,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (var request = UnityWebRequest.Get(url))
            {
                UnityWebRequestAsyncOperation operation;
                try
                {
                    operation = request.SendWebRequest();
                }
                catch (InvalidOperationException error)
                {
                    throw new IOException(
                        $"Could not start loading Lottie {resource} at '{RemoveQueryAndFragment(url)}': {error.Message}",
                        error);
                }
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnCompleted(AsyncOperation _) => completion.TrySetResult(true);

                operation.completed += OnCompleted;
                try
                {
                    if (operation.isDone) completion.TrySetResult(true);
                    // Cancellation can arrive on another thread. Only signal the task from that
                    // callback so request disposal and its implicit abort stay on Unity's context.
                    using (cancellationToken.Register(() => completion.TrySetCanceled()))
                        await completion.Task;
                    cancellationToken.ThrowIfCancellationRequested();
                }
                finally
                {
                    operation.completed -= OnCompleted;
                }

#if UNITY_2020_2_OR_NEWER
                bool failed = request.result != UnityWebRequest.Result.Success;
#else
                bool failed = request.isNetworkError || request.isHttpError;
#endif
                if (failed)
                    throw new IOException(
                        $"Could not load Lottie {resource} at '{RemoveQueryAndFragment(url)}' " +
                        $"(response {request.responseCode}): {request.error}");
                return request.downloadHandler.data;
            }
        }
    }
}
