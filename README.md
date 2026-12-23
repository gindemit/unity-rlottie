# Unity Lottie Animation Plugin
![GitHub release](https://img.shields.io/github/release/gindemit/unity-rlottie.svg)
![Unity version](https://img.shields.io/badge/unity-2022.3+-green.svg)
![License](https://img.shields.io/github/license/gindemit/unity-rlottie.svg)

**[Version 0.9.3](https://github.com/gindemit/unity-rlottie/releases/tag/0.9.3)** fixes a crash on iOS when an animation is disposed right after it is created.

**[Version 0.9.2](https://github.com/gindemit/unity-rlottie/releases/tag/0.9.2)** fixes missing shapes, colors in Linear projects on Metal, recovery from failed texture uploads, and the macOS library's minimum version.

**[Version 0.9.1](https://github.com/gindemit/unity-rlottie/releases/tag/0.9.1)** removes the native file logger's idle polling thread ([issue #76](https://github.com/gindemit/unity-rlottie/issues/76)).

**[Version 0.9.0](https://github.com/gindemit/unity-rlottie/releases/tag/0.9.0)** adds optional Unity Timeline playback and an importable Timeline Showcase sample.

**[Version 0.8.0](https://github.com/gindemit/unity-rlottie/releases/tag/0.8.0)** adds portable PNG and JPEG support for Lottie image layers, including a Unity importer and runtime asset resolution.

Welcome to the **Unity Lottie Animation** plugin! This Unity library enables you to play Lottie animations as Texture2D in your Unity projects. It's a powerful and easy-to-use solution that leverages Samsung's [rlottie](https://github.com/Samsung/rlottie) library to bring smooth Lottie animations to your games and applications.

Lottie loads and renders animations and vectors exported in the bodymovin JSON format. Bodymovin JSON can be created and exported from After Effects with bodymovin, Sketch with Lottie Sketch Export, and from Haiku.

For the first time, designers can create and ship beautiful animations without an engineer painstakingly recreating it by hand. Since the animation is backed by JSON they are extremely small in size but can be large in complexity!

## Features

* Play Lottie animations as Texture2D in Unity
* Easy integration and usage
* High performance and low memory footprint
* Uses Samsung's rlottie library internally
* Compatible with Unity 2019.4 and later

## Supported Platforms

* Android
* iOS
* Windows
* OSX
* Linux
* WebGL 2

## Installation

To install the Unity Lottie Animation to Texture2D plugin using the Unity Package Manager, follow these steps:

1. Open your Unity project and navigate to `Window` > `Package Manager`.
2. Click the `+` button in the top-left corner and select `Add package from git URL...`.
3. Enter the following URL and click `Add`:
   ```
   https://github.com/gindemit/unity-rlottie.git?path=/unity/RLottieUnity/Assets/LottiePlugin/#0.9.3
   ```

## Quick Start

### Native library contract

Update the managed scripts and platform native libraries together. The managed
code requires the current native API; missing libraries or exported functions
are integration errors and must not be hidden with compatibility fallbacks.
Contributors and subagents must follow this rule when changing native calls.
Device/backend capability checks and recovery from reported upload failures
remain part of normal rendering behavior.

iOS uses native Metal rendering and polls the pending-upload count through
`__Internal`. WebGL uses its own native upload queue and stages the static
libraries for the installed Unity version during player builds.

The `LottiePlugin.UI` namespace includes a `AnimatedImage` class which allows you to use Lottie animations as `RawImage` in your Unity game.
Here are the steps to use the `AnimatedImage` class in your Unity project:

1. **Import the Class:** First, make sure the `AnimatedImage` class is included in your Unity project.

2. **Create an RawImage:** In your Unity scene, create a new RawImage UGUI game object and attach the `AnimatedImage` script to it.

3. **Assign Parameters:** In the `AnimatedImage` component, you will see several parameters:

    - **Animation Json**: A `TextAsset` representing the JSON data for your Lottie animation. You can drag and drop it from your Assets folder.
    - **Texture Width**: Defines the width of the texture for the animation. Increasing this value will improve the quality of the animation by increasing the number of pixels, but it may also impact performance, especially on lower-end hardware.
    - **Texture Height**: Defines the height of the texture for the animation. Similar to Texture Width, increasing this value enhances the quality of the animation by adding more pixels, but it could potentially degrade performance on less powerful devices.
    - **Animation Speed**: Speed at which animation plays. 1 is normal speed.
    - **Play On Awake**: If checked, the animation will start playing as soon as the scene starts.
    - **Loop**: If checked, the animation will keep playing in a loop.

    Fill these in according to your needs.

4. **Play/Stop the Animation:** You can use the `Play()` and `Stop()` methods to control the animation at runtime. You can call these from any other script.

    ```csharp
    // Get a reference to the AnimatedImage
    AnimatedImage animatedImage = gameObject.GetComponent<AnimatedImage>();

    // Play the animation
    animatedImage.Play();

    // Stop the animation
    animatedImage.Stop();
    ```
And that's it! You are now able to use Lottie animations in your Unity projects using the `AnimatedImage` class.

### Play a Lottie animation on a SpriteRenderer

Add **Lottie > Animated Sprite** to a GameObject and assign a Lottie JSON `TextAsset`.
Set the texture dimensions, pivot, and pixels per unit on `AnimatedSprite`. Use the
`Loop` setting for continuous playback and the `SpriteRenderer` for tint, flips,
and sorting. The component uses an unlit material
that blends RLottie's premultiplied alpha. If you supply a custom material, use a
shader that accepts premultiplied-alpha sprite textures.

### Play Lottie animations with images

Use **Assets > Lottie > Create Image-Ready Copy** to import a JSON export with
separate PNG or JPEG files. For file, StreamingAssets, or downloaded animations,
see the [image assets guide](docs/lottie-image-assets.md).

To load an animation from code, call `AnimatedSprite.LoadFromAnimationJson` and
then `Play()`. `Pause()` holds the current frame and `Stop()` returns to frame zero.

### Synchronize with Unity Timeline

Timeline is optional. Install Unity's **Timeline** package (1.2 or newer) to use
Lottie Track and Lottie Clip.

#### Try the Timeline Showcase

1. Install **Timeline** through **Window > Package Manager**.
2. Select **Lottie Animation** in Package Manager, open **Samples**, and click
   **Import** next to **Timeline Showcase**.
3. Open `Assets/Samples/Lottie Animation/<version>/Timeline Showcase/Timeline Showcase.unity`.
4. Select **Lottie Sequence** in the Hierarchy and open **Window > Sequencing >
   Timeline**. Enable **Preview** and scrub the playhead in either direction.
   At 3 seconds both the UI reward and world-space beacon are visible in Game view.
5. Select **Fast reward replay**. It starts at 5 seconds, skips the first
   0.5 seconds of the source, plays at 2x speed, and loops until the clip ends.

See the [24-second Editor showcase](https://github.com/gindemit/unity-rlottie/releases/download/0.9.0/rlottie-timeline-showcase.mp4).

#### Set up your own sequence

1. Assign a JSON asset to an **Animated Image** or **Animated Sprite** component
   and turn off **Play On Awake**.
2. Open **Window > Sequencing > Timeline** and select a GameObject with a
   **Playable Director**. Create a Timeline asset if the director needs one.
3. Add a **Lottie Track** and drag the animated GameObject into the track's
   binding field. Use one Lottie track per animated GameObject.
4. Right-click the track and add a **Lottie Clip**. Move or trim it alongside
   your audio, camera, or animation tracks. Turn on **Preview** and drag the
   playhead to see the corresponding Lottie frame.

The clip uses the JSON assigned to the bound component. **Clip In** selects a
starting point in the source and **Speed Multiplier** retimes it. If the clip is
longer than the source, it holds the last frame unless you enable **Loop
Source** in the clip Inspector. In a gap or when the director stops, the track
restores the frame or renderer state that was visible before the clip. Use an
Activation Track if you want to hide the object outside its clip.

## Review a Lottie export

Use [the local export review command](docs/lottie-creator-export-review-2026-11-23.md#what-changed)
to find compatibility issues in self-contained vector JSON and render a transparent
filmstrip with the Windows plugin. The command can also write a separate copy that
corrects misplaced shape type keys for the pinned rlottie parser.

## Logging

The plugin logs warnings and errors by default. To change the global native log
level at runtime, call:

```csharp
LottiePlugin.LottieAnimation.SetGlobalLogLevel(LottiePlugin.LottieLogLevel.Info);
```

Choose `Info` for diagnostic messages, `Error` for errors only, or `None` to
silence native logging. This works with the native libraries supplied by the
plugin; no native rebuild is needed. The global setting controls messages
without a specific animation instance, including texture upload messages.
For an individual animation, set `LottieAnimationOptions.LogLevel` when loading
it or change its `LottieAnimation.LogLevel` property later. The `AnimatedImage`
and `AnimatedButton` components also expose an individual Log Level setting in
the Inspector.

## Example

Here's an example of how to use the `AnimatedImage` class:

```csharp
// Attach this script to a GameObject with AnimatedImage component

using UnityEngine;
using LottiePlugin.UI;

public class AnimationController : MonoBehaviour
{
    private AnimatedImage animatedImage;

    private void Awake()
    {
        animatedImage = GetComponent<AnimatedImage>();
    }

    private void Start()
    {
        animatedImage.Play(); // Start the animation
    }

    private void OnDisable()
    {
        animatedImage.Stop(); // Stop the animation
    }
}
```
This script, when attached to the same GameObject as the `AnimatedImage` component, will start the animation when the game starts and stop it when the GameObject is disabled.

## Playback callbacks

`LottieAnimation` exposes C# events. `AnimatedImage` exposes the same events as UnityEvents in its Inspector.

| Callback | When it fires |
| --- | --- |
| `Started`, `Paused`, `Stopped` | On play, pause, or stop. Natural completion also emits `Stopped`. |
| `Resumed` | After `Started` when playback continues at the paused frame. `TogglePlay()` uses the same callbacks. |
| `Completed` | Once per non-looping playback when the timeline reaches or crosses its end. On `AnimatedImage`, **Stop On Last Frame** controls whether the output holds the last frame or resets to frame zero. Set `LottieAnimation.Loop = false` for one-shot playback through the C# API. |
| `LoopCompleted` | When playback wraps, with the number of loops crossed by the update. |
| `MarkerReached` | When playback crosses a marker's start frame, with its crossing count. One update can report skipped markers and multiple crossings. Explicit draws and seeks emit no marker events. |
| `FramePresented` | With the zero-based frame number after Unity applies the managed upload or the native render callback successfully submits the update to the output texture. Native uploads can coalesce between Unity ticks. This event describes a texture update and does not guarantee display scanout. |

```csharp
animatedImage.Completed.AddListener(image => ContinueAfterAnimation());
animatedImage.MarkerReached.AddListener((name, count) => HandleMarker(name, count));
animatedImage.Play();
```

## Other Examples

Check out the 'Scene UI' Sample in Unity Package manager.

1. Open your Unity project and navigate to `Window` > `Package Manager`.
2. Select the installed Lottie Animation package on the left
3. Fold out the Samples section
4. Click 'Import' button on the Scene UI sample
5. After importing it will ask you to copy the sample animations to the Assets/StreaminAssets folder
6. Click 'Copy' button in the 'Missing lottie animations' dialog
7. Open the 'SampleScene' from the sample in 'Assets/Samples/Lottie Animation/[version]/Scene UI/Scenes/' folder
8. Hit play in Unity editor

https://github.com/gindemit/unity-rlottie/assets/5675979/3301d00e-fc9e-49c0-bc7f-7408f1f72ce4

## Android device tests

From the repository root, use one USB-connected Android device with debugging enabled and the project's Unity editor with Android Build Support installed.

```powershell
$editor = "$env:ProgramFiles\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe"
.\scripts\ci\run-android-qualification.ps1 -Unity $editor -ProjectPath .\unity\RLottieUnity `
    -OutputDirectory "$env:TEMP\rlottie-qualification" -LifecycleCycles 120
```

The runner builds and launches Vulkan and OpenGL ES 3 players, checks rendered pixels and texture disposal, and runs the plugin's Android runtime assembly. Read `qualification.json` for pass counts, backend names, failures and evidence paths. Each backend also produces a screenshot, full player log and detailed JSON. The runtime suite writes NUnit XML that the runner can recover over USB after an editor heartbeat timeout.

## Core performance regression checks

[Core performance](https://github.com/gindemit/unity-rlottie/actions/workflows/core-performance.yaml) runs after core changes on `main` and on same-repository pull requests targeting `main`. It builds the Release native plugin and a Unity player for each revision. A single Linux runner alternates five baseline/candidate launch pairs with the same animation and measures repeated file loads, loads from JSON data, CPU frame rasterization and parallel frame preparation. The baseline is the previous tip for pushes and the base commit for pull requests. Use workflow dispatch to compare explicit SHAs, including trusted revisions from external pull requests that need repository Unity credentials to run.

Each launch uses the median of nine measured rounds after a warmup round. The job fails when at least three pairs exceed both the 12% CPU slowdown limit and that metric's absolute millisecond floor. The step summary shows the paired changes. The `core-performance-results` artifact contains the thresholds, per-pair results, raw timings and player logs.

For CPU and native D3D12 measurements on a Windows GPU, run the following from the repository root with Unity 2022.3.62f3 and Python 3 installed. It stages both Git revisions outside the checkout and uses their packaged Windows DLLs. The D3D12 pass measures draw time, player frame time and p95 disposal latency after an upload, with a 15% relative limit and per-metric absolute floors. The hosted check uses Unity's headless graphics device. Android device qualification remains a separate check.

```powershell
./scripts/benchmarks/run-windows-core-performance.ps1 -Baseline 7f56e754 -Candidate 1246a098 `
  -Unity 'C:/Program Files/Unity/Hub/Editor/2022.3.62f3/Editor/Unity.exe' `
  -ResultsRoot 'C:/benchmarks/rlottie-core-comparison'
```

## Documentation

* [Texture upload paths and Vulkan native-upload analysis](docs/texture-upload-platform-matrix.md)
* [Markers, CPU rasterization, and shared frame caches](docs/markers-and-shared-frame-cache.md)
* [Runtime fill/stroke color overrides and semantic palette slots](docs/runtime-color-overrides.md)
* [Marker/cache implementation validation (2026-09-11)](docs/marker-frame-cache-validation-2026-09-11.md)

## Support

If you encounter any issues or have questions, please [create an issue](https://github.com/gindemit/unity-rlottie/issues/new) on GitHub.

## Credits

This plugin is built on top of Samsung's [rlottie](https://github.com/Samsung/rlottie) library, which is used internally for Lottie animation rendering.

## License

This project is licensed under the MIT License. See the [LICENSE](LICENSE) file for details.
