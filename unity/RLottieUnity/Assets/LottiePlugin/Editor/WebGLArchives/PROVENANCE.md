# WebGL archive provenance

## Stable 0.9.2 archives

Both archives of all four variants were rebuilt from `65d2756c` with
rlottie dependency `ade90958af8d39f385851f9906f54a5db6ae4b9e` in Release mode with native tracing disabled. The new
dependency parses shapes the same wherever their `ty` field is. The raster worker
sidecars are relinked from these archives. The inactive `Plugins/WebGL` archives come from
[native build 51388199213](https://github.com/gindemit/unity-rlottie/actions/runs/51388199213).

| Archive variant | Unity editor toolchain | Plugin SHA-256 | rlottie SHA-256 |
|---|---|---|---|
| Legacy | 2022.3.62f3 | `ebf5903a3278694ee4c5f2d42a517001d9fff6b436001c859f38857b02c94f84` | `f092c4c4847cb3e770c9535443abb0fd7f27976082eb053b6493f61fd2b9a17e` |
| Legacy2021 | 2021.3.45f2 | `cfafa4a0e84c841b45547544c8be5b33c6048f8553feabd9080022694bcb4255` | `f87b0ffcb56a85491a5c389f11e4e76f4632243efe954c5e59d126112381a933` |
| Legacy2019 | 2019.4.41f2 | `8a2539b13d4314de389c4770e543926c625c386c5809f0b200f9eb320aebf5a5` | `d0752474f2ee641b2c6ea5c40d2c6682d15d05eca647411010f921213784e2d9` |
| WasmExceptions | 6000.5.3f1 | `fb79649601b8bdf61bc7718d4c4f7b2127076db6b9a7c246007bcf251615bda9` | `f54e2c2dac771655f1ab43b619a6dcf16256200711b6ed1e1311b50cef3b19b9` |

## Stable 0.6.0 plugin archives

The four Unity-specific WebGL plugin archives were rebuilt from
`98e30eb9` with rlottie `e9bf55b786c33ad2291d35a0e6885dde5f988c1d`.
All variants export `lottie_get_frame_upload_status`. The shipped rlottie
archives and raster worker sidecars are carried forward from 0.5.0.
The inactive `Plugins/WebGL` plugin archive comes from
[native build 47615113085](https://github.com/gindemit/unity-rlottie/actions/runs/47615113085).

| Archive variant | Unity editor toolchain | Plugin SHA-256 |
|---|---|---|
| Legacy | 2022.3.62f3 | `ebf5903a3278694ee4c5f2d42a517001d9fff6b436001c859f38857b02c94f84` |
| Legacy2021 | 2021.3.45f2 | `cfafa4a0e84c841b45547544c8be5b33c6048f8553feabd9080022694bcb4255` |
| Legacy2019 | 2019.4.41f2 | `27ee2ef01e349c435e083f4d2b71a4175f7fbd7d39519c4c1d393a57a9542d87` |
| WasmExceptions | 6000.5.3f1 | `fb79649601b8bdf61bc7718d4c4f7b2127076db6b9a7c246007bcf251615bda9` |

## Stable 0.5.0 plugin archives

All four WebGL plugin archives were rebuilt from `af3f18fbbfccbbddf22a9db41d3b2708a70f46dc` with rlottie
`e9bf55b786c33ad2291d35a0e6885dde5f988c1d` in Release mode with native tracing
disabled. The Legacy2019 dependency archive was also refreshed and has SHA-256
`627a6003cb0a479da6e9e8c3114155549054ce2b3c4a5d5397abd2e50d58df1a`. The other dependency archives rebuilt byte for byte
against the existing copies, so their hashes and raster-worker sidecars retain
their provenance.

| Variant | Unity toolchain | Plugin SHA-256 |
|---|---|---|
| Legacy | 2022.3.62f3 | `565914201c79cd79bd47bb0199f2821bf6cb98a674ef5ff58df1edee8f9e476f` |
| Legacy2021 | 2021.3.45f2 | `3ef9b6cc55259bbb69ab086404b74a5e25326a2dcf535adcdb69618a784b9c0c` |
| Legacy2019 | 2019.4.41f2 | `96c532c50a78c1fca3c08abab0abe59f930b61f9e4a76d8b9524b048402d54bc` |
| WasmExceptions | 6000.5.3f1 | `0e368698c6b023081b21554b50eeb72acc783cd118d887731deb8723ab85d81d` |

## WasmExceptions plugin refresh — 2026-11-25

The Unity 6.5+ plugin archive was rebuilt from `2bf37397ef5d5047658d6468060f958ea9a86a2c`
with Unity 6000.5.3f1's bundled Emscripten 4.0.20-git in Release mode, with
Wasm exceptions enabled and native tracing disabled. Its SHA-256 is
`0e368698c6b023081b21554b50eeb72acc783cd118d887731deb8723ab85d81d`. The 21 public WebGL plugin exports match the previous archive.
The rebuilt rlottie dependency archive matched the existing archive byte for
byte, so its existing archive and raster worker sidecar retain their provenance.
The Legacy, Legacy2021 and Legacy2019 variants still have the October provenance
below.

## Historical pending-event revision — 2026-10-24

The four plugin archives below supersede the dated plugin hashes later in this
document. They are ordinary, trace-disabled builds of source `88a506b715bd0830bd788bec78dc6c96dbcb8ef2`,
dependency `e9bf55b786c33ad2291d35a0e6885dde5f988c1d`, for the reviewed pending-event
order in `docs/recovery/webgl-pending-events-2026-10-24.md`. Each adds exactly
`lottie_get_webgl_pending_upload_count` to the ordinary C API. No old C export is
removed. The existing rlottie archive bytes, sidecars, GUIDs and inactive
Plugins/WebGL archives are retained unchanged.

| Variant | Installed Unity toolchain | Plugin SHA-256 |
|---|---|---|
| WasmExceptions | 6000.5.3f1 | `65f22f125419daa0b035167485cc56589501449f0d10e6a57071a5dff9a658db` |
| Legacy | 2022.3.62f3 | `d84c5244be266431a6759f40605cef89fbebda08497c1f04216d7192659a4ad8` |
| Legacy2021 | 2021.3.45f2 | `86c1c10be8541dee23cf9b98f47edd9cecfd1547ac571adcadb0840851a2458c` |
| Legacy2019 | 2019.4.41f2 | `4894f1ca6be1a8c873e59589b17deb5e5de4d56f6da13086155b43ca48595010` |

External compile commands, source hashes, logs and symbol inventories are under
`C:/Users/khind/Documents/Codex/evidence/crazygames-analytics-2026-10-23/resume-owner-2026-10-24/native-<Variant>/`.
All use Release, WebAssembly ON, native trace OFF, the named LottiePlugin target;
only WasmExceptions enables Wasm exceptions. Legacy2019 uses Fastcomp backend0
and an external cache. Current ordinary staging and diagnostic validation pins
move together to this baseline. Prior diagnostic manifests retain their old
baseline and must fail current validation; their original receipts remain intact.
Native build/export checks do not establish player linking or device acceptance.

## Historical archive delivery — 2026-10-10


The ABI-specific archives were first introduced by upstream commit `d91e616`
(`Support Unity 6000.5 WebGL exception ABI`). Inspection of that commit's
archives found they lacked C API exports referenced by the package's current
`NativeBridge.cs` (including `lottie_apply_color_overrides`), so those stale
artifacts are replaced here with builds from the exact upstream source checkout
below. All variants are stored as inert `.bytes` assets so Unity does not
import or link them directly. The Editor prebuild stage selects one pair,
verifies its SHA-256, and imports temporary PluginImporters under the consuming
project's `Assets/LottiePlugin.GeneratedWebGL`.

| Variant | Unity selection | `libLottiePlugin.a.bytes` SHA-256 | `librlottie.a.bytes` SHA-256 |
|---|---|---|---|
| Legacy | Unity 2020, 2022, and 6000 before 6000.5 | `b3d32adefdcfab13612323900f31a0addeafd254959d69d0b9a7fe6c9399e6e1` | `754e15e226e819e83bc0d6e8e1ea22a8b1bf882c304ef1b2361bd4a2b7762cbb` |
| WasmExceptions | `UNITY_6000_5_OR_NEWER` | `088d14b0909acdc6076e1ff1525e8a6d69094d284d4151fc03b6a6ee75504a51` | `b17cda443208f9c746a6610e8edee79257684fdd8ae39f93f8df3a1263d908da` |
| Legacy2021 | Unity 2021 | `c57c5d811ebf986dfb1c6008cb319ad041ecba7c5a62a0b8d59e93bc2d9462ed` | `b5078d63c82615a8ad23940d5a67d49a6f01c0e40ebe3efea0142e16932b141c` |
| Legacy2019 | Unity 2019 | `e03a47196fb953fd15904324c378d9a9b74394ab17c0dfe44136c1a3ff7418de` | `42dc8c94ed02a010e77f84707015822adc6b18381e94f23273ecd9facf58424a` |

All four pairs were rebuilt on 2026-10-10 from source commit `e48599d`
with rlottie dependency `e9bf55b` (Samsung upstream through `ea06d2f`).
Legacy uses Unity 2022.3.62f3's bundled Emscripten toolchain; WasmExceptions
uses Unity 6000.5.3f1's bundled Emscripten 4.0.20-git toolchain. The
Legacy2021 pair uses the bundled Unity 2021.3.45f2 toolchain against the same
native sources, because the Unity 2022 archives reference newer libc++ symbols
that Unity 2021 cannot link. Legacy2019 uses Unity 2019.4.41f2's bundled
Fastcomp compiler with `EMCC_WASM_BACKEND=0` against the same sources. The
`LottiePlugin` CMake target was built with `RLOTTIE_WEB_ASSEMBLY=1`,
`LOTTIE_MODULE=OFF`, `BUILD_SHARED_LIBS=OFF`, Release mode, and
`RLOTTIE_WEBGL_WASM_EXCEPTIONS=OFF` for the Legacy variants or `ON` for
WasmExceptions.
`llvm-nm` confirmed the color override and WebGL render-event exports in the
rebuilt plugin archives. The source tree's default CMake `all` target also
attempts to build
rlottie's unrelated `lottie2gif.js` example, which fails under Unity's emsdk
4.0.20; the named `LottiePlugin` target itself succeeds.

The generated `.bytes` archives are not byte-identical to the package's
existing `Plugins/WebGL/*.a` files. Those files remain in place with their
existing GUIDs for source history, but their PluginImporter settings now
exclude WebGL. The native release workflow updates these inactive assets
independently of the ABI-specific archives. No equality between those binaries
and the regenerated ABI-specific archives is claimed.

The two checked-in `Plugins/WebGL/*.a` assets keep their existing GUIDs while
their importer compatibility is disabled. The original four archived `.bytes`
assets keep their upstream GUIDs; the Unity 2019 and 2021 pairs have their own
asset GUIDs. Removing the old editor selector retires only its
script GUID (`2f70a322a1014ad08bd91bfba9e85107`); it is not referenced by a
scene or serialized asset. The replacement stager has GUID
`4a80ef42f8f948639f03db66489d0c27`. Generated player-local archive GUIDs are
stable constants in the stager and do not live in PackageCache.

The temporary generated PluginImporter GUIDs are stable constants in the
stager and are removed with the generated assets after a successful build. A
failed build can leave the owned staging directory behind; the next build
preprocess callback verifies its ownership marker and removes it before staging
again. No file is written under PackageCache or the resolved package path.

The stager resolves its source root from the assembly's resolved UPM package
path when imported as a Git package. For the repository's direct
`Assets/LottiePlugin` layout it locates its own MonoScript and derives the
package root from `Assets/LottiePlugin/Editor/src`. Focused Editor tests cover
both layouts and the fail-closed case. A WebGL build of the upstream
`unity/RLottieUnity` project (which uses the direct Assets layout) succeeded
under Unity 6000.5.3f1 and logged selection of the verified WasmExceptions
pair.
