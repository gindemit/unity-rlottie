# Linux x86-64 package build

The Linux player plugin is built with a generic x86-64 instruction set. Build on a system with a compatible runtime ABI, such as Ubuntu 22.04 with GCC 11, and use an external directory for build and staging files.

```bash
cmake -S projects/CMake -B /tmp/rlottie-linux-build \
  -DCMAKE_BUILD_TYPE=Release -DRLOTTIE_LINUX=ON \
  -DUSE_UNITY_PLUGINAPI=ON -DRLOTTIE_REQUIRE_NATIVE_VULKAN=ON \
  -DCMAKE_C_FLAGS="-march=x86-64 -mtune=generic" \
  -DCMAKE_CXX_FLAGS="-march=x86-64 -mtune=generic" \
  -DBUILD_TESTING=ON -DLOTTIE_NATIVE_OUTPUT_ROOT=/tmp/rlottie-linux-stage
cmake --build /tmp/rlottie-linux-build --parallel
ctest --test-dir /tmp/rlottie-linux-build --output-on-failure
```

The shared library is staged at `/tmp/rlottie-linux-stage/Release/Plugins/Linux/x86_64/libLottiePlugin.so`. Check its exported Unity and Lottie symbols and its GLIBC and GLIBCXX requirements with `nm -D --defined-only` and `readelf --version-info`. Then run the Unity player smoke checks on a supported Linux target and compare the external and embedded image pixels before packaging the library.
