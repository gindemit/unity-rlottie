# Images in Lottie animations

Unity RLottie supports PNG and JPEG image layers. The Lottie JSON must contain an image asset and a layer that references its ID. Importing an unrelated Unity Sprite does not add an image layer to an animation.

## Import an animation and its images

Keep the export together in the Unity Project window. With `"u":"images/"` and `"p":"img_1_0.png"`, use this layout:

```text
Assets/Lottie/
  animation.json
  images/
    img_1_0.png
```

Select the JSON and choose **Assets > Lottie > Create Image-Ready Copy**. Unity creates an `.lottiejson` source next to the original and imports it as a `TextAsset`. Assign that asset to **Animated Image**, **Animated Button**, or **Animated Sprite**. Select the new asset to see each Lottie image ID, its path in the JSON, and the Unity image the importer resolved.

The `.lottiejson` is an editable copy. When you re-export the animation, replace the contents of the existing `.lottiejson` file to keep its Inspector mappings and scene references. Unity reimports it when a source image changes.

If an export contains a workstation-specific path such as `D:/Projects/Test/Assets/Lottie/`, use the image row's override to assign the intended PNG or JPEG from the Unity Project. The importer embeds the whole source image. You can also fix the export to use a relative path. For a PNG next to the JSON, use an empty `u` and set `p` to the file name. Import errors identify missing files, unsupported image formats, or paths that require a mapping.

If the exporter already embeds images, assign that JSON directly. It already contains the image data.

## Load an animation at runtime

For regular files on desktop or in a mobile app's writable data directory, load the JSON from disk. Paths in its image records resolve from the JSON directory. For a JSON string and a separate local root directory, call `LoadFromJsonData` with that directory.

```csharp
using LottiePlugin;

using (var animation = LottieAnimation.LoadFromJsonFile(localJsonPath, 256, 256))
{
    animation.DrawOneFrame(0);
    // Use animation.OutputTexture while the animation is alive.
}
```

For packaged StreamingAssets, keep the same relative layout and await the asynchronous loader before starting playback. This works with the special streaming URLs used by Android and WebGL.

```csharp
string json = await LottieImageDownloads.LoadStreamingAssetAsync(
    "Lottie/animation.json", cancellationToken);
animatedImage.LoadFromAnimationJson(json, 256, 256);
animatedImage.Play();
```

For a hosted JSON and loose images, use `LottieImageDownloads.LoadAsync(animationUrl, cancellationToken)`. Images resolve relative to the JSON URL. Use HTTPS for deployed content. Cross-origin WebGL requests require the server to allow the game's origin. Use a custom resolver if images need their own signed URLs or authorization headers. Run Unity request and playback code on the Unity main thread.

For assets already fetched by your app or stored through a custom provider, call `LottieImageAssets.Prepare(json, resolve)` or await `LottieImageDownloads.PrepareAsync(json, resolve, cancellationToken)`. Resolve each reference by its `Id` for custom mappings, or by its validated `RelativePath` for an ordinary export. Return the original encoded PNG or JPEG bytes. Use the resulting string with the existing animation, CPU rasterizer, or frame-cache data API. For example:

```csharp
string prepared = LottieImageAssets.Prepare(json, image => pngBytesById[image.Id]);
animatedImage.LoadFromAnimationJson(prepared, 256, 256);
```

## What happens before rendering

The importer and runtime readers convert external image references into the embedded data URI format understood by the packaged rlottie decoder. The built animation carries its image bytes, and the renderer uses the same native image path on each platform. Reuse prepared JSON if you create multiple animations from it. Vector-only and already embedded JSON retain their original string, and image preparation does no work per frame.

The default path resolver accepts portable relative paths under the chosen source directory. Use an explicit mapping for absolute references and images outside that directory. The runtime disk loader also requires an explicit resolver for linked files or subdirectories. Missing files, empty resolver results, unsafe paths, unsupported image signatures, and unsuccessful requests report a loading or import error. Image signature checks recognize supported formats. Keep source images valid and use a rendered preview to verify their contents.
