using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
#if UNITY_2020_2_OR_NEWER
using UnityEditor.AssetImporters;
#else
using UnityEditor.Experimental.AssetImporters;
#endif
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace LottiePlugin.Editor
{
    [ScriptedImporter(1, "lottiejson")]
    internal sealed class LottieImageImporter : ScriptedImporter
    {
        [Serializable]
        private struct ImageOverride
        {
            public string Id;
            public Texture2D Image;
        }

        [SerializeField] private ImageOverride[] _imageOverrides = Array.Empty<ImageOverride>();

        public override void OnImportAsset(AssetImportContext context)
        {
            try
            {
                string json = File.ReadAllText(GetSourceFile(context.assetPath));
                LottieImageAssets.ImageSlot[] slots = new LottieMarkerSet.ValidatedSource(json).ImageSlots;
                var paths = new Dictionary<string, string>(StringComparer.Ordinal);
                bool failed = false;
                foreach (LottieImageAssets.ImageSlot slot in slots)
                {
                    LottieImageReference image = slot.Image;
                    try
                    {
                        string path = ResolveAssetPath(context.assetPath, image, GetOverride(image.Id));
                        context.DependsOnSourceAsset(path);
                        if (!File.Exists(GetSourceFile(path)))
                            throw new FileNotFoundException("No image at '" + path + "'. Add it there or assign an Image Override.", path);
                        paths.Add(image.Id, path);
                    }
                    catch (Exception exception) when (IsImportError(exception))
                    {
                        context.LogImportError("Lottie image '" + image.Id + "': " + exception.Message);
                        failed = true;
                    }
                }

                if (failed)
                    return;

                var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                string prepared = LottieImageAssets.Prepare(json, slots, image =>
                {
                    string path = paths[image.Id];
                    if (!images.TryGetValue(path, out byte[] bytes))
                    {
                        bytes = File.ReadAllBytes(GetSourceFile(path));
                        images.Add(path, bytes);
                    }
                    return bytes;
                });
                var asset = new TextAsset(prepared) { name = Path.GetFileNameWithoutExtension(context.assetPath) };
                context.AddObjectToAsset("animation", asset);
                context.SetMainObject(asset);
            }
            catch (Exception exception) when (IsImportError(exception))
            {
                context.LogImportError("Cannot import '" + context.assetPath + "': " + exception.Message);
            }
        }

        private Texture2D GetOverride(string id)
        {
            foreach (ImageOverride entry in _imageOverrides)
            {
                if (!string.Equals(entry.Id, id, StringComparison.Ordinal))
                    continue;
                if (entry.Image == null)
                    throw new FileNotFoundException("The assigned Image Override is missing. Reassign or clear it in the Inspector.");
                return entry.Image;
            }
            return null;
        }

        internal static string ResolveAssetPath(string animationPath, LottieImageReference image, Texture2D imageOverride)
        {
            string path;
            if (imageOverride != null)
            {
                path = AssetDatabase.GetAssetPath(imageOverride);
                if (string.IsNullOrEmpty(path))
                    throw new ArgumentException("Assign an image source asset from the Project window.");
            }
            else
            {
                string folder = Path.GetDirectoryName(animationPath);
                path = Path.Combine(folder, image.RelativePath).Replace('\\', '/');
            }

            string extension = Path.GetExtension(path);
            if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Unsupported image source '" + path + "'. Assign a PNG or JPEG as an Image Override.");
            return path;
        }

        internal static string GetSourceFile(string assetPath)
        {
            if (!assetPath.StartsWith("Packages/", StringComparison.Ordinal))
                return assetPath;

            PackageInfo package = PackageInfo.FindForAssetPath(assetPath);
            if (package == null)
                throw new FileNotFoundException("Could not resolve the package containing '" + assetPath + "'.", assetPath);
            return Path.Combine(package.resolvedPath, assetPath.Substring(package.assetPath.Length + 1));
        }

        internal static bool IsImportError(Exception exception)
        {
            return exception is ArgumentException || exception is FormatException || exception is NotSupportedException ||
                exception is IOException || exception is UnauthorizedAccessException || exception is InvalidOperationException;
        }
    }
}
