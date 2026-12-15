# Building SMAPI Loader from Source

This guide covers building the SMAPI Loader (game launcher) for Android.

The SMAPI Loader extracts game assemblies from the Stardew Valley APK, applies Harmony patches, loads SMAPI, and launches the game.

## Prerequisites

- .NET 9 SDK (Microsoft distribution, not distro-packaged)
- Android SDK (e.g. via Android Studio)
- JDK 17 or newer (21 is supported; `tools.cmd` prefers the newest installed)
- Game DLLs from Stardew Valley APK (see the [SMAPI repository docs](../../../SMAPI-Android-1.6/docs/README.md))
- Custom Mono runtime with reflection access patches (see step 2)
- .NET 9-compatible Harmony/MonoMod libraries (see step 3)

## 1. Install .NET 9 SDK

### Linux

Distro-packaged .NET SDKs do not include the Android workload. Use Microsoft's install script:

```bash
curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 9.0
export DOTNET_ROOT=$HOME/.dotnet
export PATH=$HOME/.dotnet:$PATH
```

### Windows

Download from https://dotnet.microsoft.com/download/dotnet/9.0 or:

```powershell
Invoke-WebRequest -Uri https://dot.net/v1/dotnet-install.ps1 -OutFile dotnet-install.ps1
.\dotnet-install.ps1 -Channel 9.0
```

### Install the Android workload

```bash
dotnet workload install android
```

## 2. Custom Mono Runtime

The stock .NET 9 Mono runtime (`libmonosgen-2.0.so`) restricts reflection access to private/protected members. SMAPI and Harmony require unrestricted reflection to patch game methods. A custom-built Mono runtime with these restrictions removed must be used.

### Install the custom runtime

A pre-built custom `libmonosgen-2.0.so` is included in the repo at `SharedLibs/native/arm64-v8a/`. Copy it into the SDK pack:

```bash
# Backup the stock runtime
cp ~/.dotnet/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64/9.0.14/runtimes/android-arm64/native/libmonosgen-2.0.so \
   ~/.dotnet/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64/9.0.14/runtimes/android-arm64/native/libmonosgen-2.0.so.stock.bak

# Copy the custom runtime from the repo
cp SharedLibs/native/arm64-v8a/libmonosgen-2.0.so \
   ~/.dotnet/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64/9.0.14/runtimes/android-arm64/native/libmonosgen-2.0.so
```

The runtime pack version **must be `9.0.14`**. The custom `libmonosgen-2.0.so` in `SharedLibs/` is
built for that exact runtime; replacing the native library of any other pack version (9.0.x or 10.x)
crashes the game at startup. Check what is installed with:

```bash
ls ~/.dotnet/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64/
```

### Windows equivalent path

```
%LOCALAPPDATA%\Microsoft\dotnet\packs\Microsoft.NETCore.App.Runtime.Mono.android-arm64\9.0.14\runtimes\android-arm64\native\libmonosgen-2.0.so
```

`dotnet-install.ps1` installs under `%LOCALAPPDATA%\Microsoft\dotnet`. If you used the official
installer instead, the SDK and packs live under `C:\Program Files\dotnet` — adjust the root to match.

## 3. Harmony and MonoMod Libraries

The loader uses Harmony for runtime method patching. The stock Harmony 2.3.x and MonoMod libraries are **not compatible** with .NET 9 — `System.Reflection.Emit.LocalBuilder` was made abstract in .NET 9, causing Harmony to crash at runtime.

You need .NET 9-compatible builds of these libraries in `SharedLibs/`:

| Library | Description |
|---------|-------------|
| `0Harmony.dll` | Harmony (thin build, ~300KB — MonoMod is separate) |
| `MonoMod.Backports.dll` | MonoMod backports |
| `MonoMod.Core.dll` | MonoMod core (includes RuntimeDetour) |
| `MonoMod.Iced.dll` | MonoMod x86/ARM disassembler |
| `MonoMod.ILHelpers.dll` | MonoMod IL helpers |
| `MonoMod.Utils.dll` | MonoMod utilities |

Note: `MonoMod.RuntimeDetour.dll` no longer exists as a separate assembly — it is merged into `MonoMod.Core.dll`.

If you have .NET 9-compatible builds (e.g. from the slaythespire2mobile project at `android/assets/dotnet_bcl/`):

```bash
cp /path/to/net9-harmony/0Harmony.dll SharedLibs/
cp /path/to/net9-harmony/MonoMod.Backports.dll SharedLibs/
cp /path/to/net9-harmony/MonoMod.Core.dll SharedLibs/
cp /path/to/net9-harmony/MonoMod.Iced.dll SharedLibs/
cp /path/to/net9-harmony/MonoMod.ILHelpers.dll SharedLibs/
cp /path/to/net9-harmony/MonoMod.Utils.dll SharedLibs/

# Remove the old RuntimeDetour (now part of MonoMod.Core)
rm -f SharedLibs/MonoMod.RuntimeDetour.dll
```

## 4. Game DLL Dependencies

The launcher has compile-time references to these three game assemblies:

- `MonoGame.Framework.dll`
- `StardewValley.dll`
- `StardewValley.GameData.dll`

For Stardew Valley 1.6.15.3 ARM64, all three were confirmed in the uploaded single APK's AssemblyStore and decompressed successfully to PE images. The AssemblyStore parser was also structurally validated against that APK (see the validation notes above).

These are proprietary game binaries. Extract them locally for your own build; **do not commit them, upload them to the repository, or include them in a public build artifact**. The launcher separately extracts runtime game assemblies from the installed game APK when it starts.

### Extract the three DLLs locally from the ARM64 blob

The repository includes `tools/extract_game_dependencies.py`. It reads the ELF-wrapped v2 AssemblyStore and writes only the three compile-time references to a local output folder. It does not modify the game APK or upload/commit the extracted DLLs.

On Termux or Linux, install Python and the small LZ4 dependency:

```bash
pkg install python
python -m pip install lz4
```

Copy the extracted `libassemblies.arm64-v8a.blob.so` into a local folder, then run from the repository root:

```bash
python tools/extract_game_dependencies.py \
  /path/to/libassemblies.arm64-v8a.blob.so \
  SMAPI-Android-1.6/src/DependenciesDll
```

The script validates the ELF payload, XABA v2 header, index size, descriptor mapping, XALZ headers, decompressed lengths, PE signatures, and the CLR/CLI metadata directory. It writes exactly these files:

- `MonoGame.Framework.dll`
- `StardewValley.dll`
- `StardewValley.GameData.dll`

The script was run against the user's uploaded ARM64 blob and extracted all three files successfully. Independent inspection confirmed each output has a valid PE signature and a mapped 72-byte CLR/CLI header. The extracted game binaries are local build inputs only and must remain untracked.

The default local dependency directory remains the sibling SMAPI source layout:

```
../../SMAPI-Android-1.6/src/DependenciesDll/
```

The project now exposes this directory as the MSBuild property `GameDependenciesDir`. If your local folder is elsewhere, pass an absolute path:

```bash
dotnet build Launcher/Launcher.csproj -c Release \
  -p:GameDependenciesDir=/absolute/path/to/DependenciesDll
```

Before resolving references, MSBuild checks that all three DLLs exist and reports the exact missing dependency. This avoids a later, less actionable compiler error. No game DLLs are stored in this repository.

## 5. Build the Loader APK

### Linux

```bash
~/.dotnet/dotnet build Launcher/Launcher.csproj \
    -c Release \
    -p:AndroidSdkDirectory=$HOME/Android/Sdk \
    -p:JavaSdkDirectory=/usr/lib/jvm/<jdk-17-or-newer>
```

### Windows

```powershell
dotnet build Launcher\Launcher.csproj `
    -c Release `
    -p:AndroidSdkDirectory="%LOCALAPPDATA%\Android\Sdk" `
    -p:JavaSdkDirectory="C:\Program Files\Eclipse Adoptium\jdk-21.0.11.10-hotspot"
```

### Windows helper script

On Windows, `tools.cmd` auto-detects the Android SDK and JDK and wraps the common commands:

```bat
tools.cmd build dev        :: fast dev build (arm64, assemblies embedded, DEBUG on)
tools.cmd build release    :: Release build (build-release.cmd copies the versioned APK to Artifacts\)
tools.cmd install dev      :: install the existing Dev APK
tools.cmd install release  :: install the existing Release APK
tools.cmd dev              :: build Dev, then install it
tools.cmd release          :: build Release, then install it
```

Extra arguments are forwarded to `dotnet build` (for example `tools.cmd build dev -v:n`).
Set `ANDROID_SERIAL` when more than one device is attached.

### Dev build behavior

A Dev APK runs the game normally: *Play Game* clones the game files, applies the Harmony patches and
launches SMAPI exactly like a Release build. `DEBUG` adds the debug-only adb command bridge
(`McpDebugReceiver`) and the " (Debug Mode)" window-title marker, so gameplay can be tested on a Dev
build without a separate Release install.

### Assembly store settings (do not change)

Keep both of these at the SDK defaults (`True`). Never set either to `False`:

| Property | Required | SDK default |
|----------|----------|-------------|
| `AndroidUseAssemblyStore` | `True` | `True` |
| `AndroidEnableAssemblyCompression` | `True` | `True` |

Why:

- **`AndroidEnableAssemblyCompression=False` crashes the app at startup.** The custom
  `libmonosgen-2.0.so` (unrestricted-reflection build, see step 2) cannot read an uncompressed
  assembly store. The APK still builds, but launching it aborts in `mono_runtime_class_init_full`
  with `FileNotFoundException: System.Private.CoreLib`. A quick tell: the
  `libassemblies.*.blob.so` contains zero `XALZ` entries instead of one per assembly.
- **`AndroidUseAssemblyStore=False` breaks every mod.** The launcher's own assemblies are then
  packed as `lib/{abi}/lib_<name>.dll.so` instead of one `libassemblies.*.blob.so`.
  `GameAssemblyManager.VerifyAssemblies` only reads the assembly store, so the BCL, MonoGame and
  Mono.Cecil DLLs are never refreshed in `Stardew Assemblies`. SMAPI's Cecil resolver then can't
  resolve mod references and logs `Broken code in <file>.dll: reference to ... (no such method)`
  for Content Patcher and most other mods.

A compressed store is slower to package than an uncompressed one, but the difference is small next to
the build itself. `EmbedAssembliesIntoApk=True` in the Dev config is fine and stays.

### Build output

The signed APK will be at:

```
Launcher/bin/Release/net9.0-android/abc.smapi.gameloader-Signed.apk
```

(`Dev` builds land in `Launcher/bin/Dev/net9.0-android/` instead.)

`build-dev.cmd` and `build-release.cmd` also copy the APK to a versioned file for distribution:

```
Artifacts/<Config>/SMAPI-Launcher-<version>-<buildCode>-<Debug|Release>.apk
```

`<version>` is `ApplicationDisplayVersion`, `<buildCode>` is the APK `versionCode` (a build
timestamp), and the copy is done by `publish-artifact.cmd`. `Artifacts/` is gitignored.

## 6. Install on Device

```bash
adb install -r Launcher/bin/Release/net9.0-android/abc.smapi.gameloader-Signed.apk
```

Or, on Windows, `tools.cmd install release` (or `tools.cmd release` to build and install in one step).

If upgrading over an existing install and the signing key differs:

```bash
adb uninstall abc.smapi.gameloader
adb install Launcher/bin/Release/net9.0-android/abc.smapi.gameloader-Signed.apk
```

Note: uninstalling removes any installed SMAPI zip and mods from the app's data directory.

---

## Changes from Original Codebase

### .NET 9 Upgrade

The game builds this loader targets are built against .NET 9. The loader must also target .NET 9 to reference the game DLLs.

**Files changed:**

- `global.json` — SDK version `9.0.312`
- `Launcher/Launcher.csproj` — `net9.0-android` target framework
- `AssemblyStore/AssemblyStore.csproj` — `net9.0` target framework

**Additional csproj changes for .NET 9 compatibility:**

```xml
<!-- Suppress version mismatch warnings from game DLLs -->
<NoWarn>$(NoWarn);CS1705;MSB3277</NoWarn>

<!-- Work around missing RuntimeConfigParserTask in Android SDK 35 -->
<GenerateRuntimeConfigurationFiles>false</GenerateRuntimeConfigurationFiles>
```

### Custom Mono Runtime

The stock .NET 9 Mono runtime makes `System.Reflection.Emit.LocalBuilder` abstract and restricts reflection access to private members. A custom-built `libmonosgen-2.0.so` with these restrictions removed is required. This file replaces the stock version in the SDK pack at:

```
~/.dotnet/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64/9.0.14/runtimes/android-arm64/native/libmonosgen-2.0.so
```

### Harmony/MonoMod .NET 9 Update

The old Harmony 2.3.4 (fat ILRepack'd DLL with embedded MonoMod and Mono.Cecil) crashes on .NET 9 due to the `LocalBuilder` abstract class change. Replaced with a .NET 9-compatible thin Harmony build + separate MonoMod libraries.

**Files changed:**

- `SharedLibs/0Harmony.dll` — Replaced with thin .NET 9-compatible build (~300KB vs ~2.4MB)
- `SharedLibs/MonoMod.Core.dll` — Updated (now includes RuntimeDetour)
- `SharedLibs/MonoMod.Iced.dll` — Updated
- `SharedLibs/MonoMod.Utils.dll` — Updated
- `SharedLibs/MonoMod.Backports.dll` — Updated
- `SharedLibs/MonoMod.ILHelpers.dll` — Updated
- `SharedLibs/MonoMod.RuntimeDetour.dll` — **Removed** (merged into MonoMod.Core)

**`Launcher/Launcher.csproj`**
- Removed `MonoMod.RuntimeDetour` reference
- Removed `Mono.Cecil` `Aliases` attribute (no longer needed without fat Harmony)

**`Launcher/Game/StardewAssembliesResolver.cs`**
- Removed `extern alias MonoCecilAlias;` directive

### Assembly Store v2 Format Support

**Validation status: structurally validated against the user's exact Stardew Valley 1.6.15.3 APK (ARM64).** The uploaded APK contained `lib/arm64-v8a/libassemblies.arm64-v8a.blob.so` (7,127,232 bytes), whose ELF64 little-endian `payload` section contained an XABA v2 store. Direct inspection confirmed:

- Header: 20 bytes; raw version field `0x80010002` (base version 2 with high-bit flags), 65 local entries, 130 global entries, and index byte size 1,560 (= 130 × 12).
- Layout: header → 130 12-byte hash/mapping entries → 65 28-byte local descriptors → 65 length-prefixed UTF-8 names → XALZ data.
- All 65 descriptor ranges were within the payload. Every descriptor's runtime mapping index was unique (0–64).
- All 130 hash-index entries resolved to the descriptor identified by their mapping index; every descriptor was referenced twice.
- All 65 XALZ payloads decompressed successfully, and each output length matched its declared uncompressed length. The three build-reference assemblies (`MonoGame.Framework.dll`, `StardewValley.GameData.dll`, and `StardewValley.dll`) were present and decompressed to PE files with an `MZ` signature.

This confirms the v2 header, index size, descriptor mapping, inline name table, and XALZ assumptions against this APK. It is a structural/parser-fixture validation, not a successful C# build, launcher runtime test, or on-device game launch. Those remain pending.

The validated store is ELF-wrapped at `lib/arm64-v8a/libassemblies.arm64-v8a.blob.so`. Keep the parser's mapping/index logic aligned with the observed payload format; revalidate if a different game APK/version or ABI is targeted.

#### V2 data layout

```
payload section:
  [0x000]                    Header (20 bytes): magic + version + local_count + global_count + index_byte_size
  [0x014]                    Hash index (global_count * 12 bytes)
  [0x014 + global_count*12]  Local entries (local_count * 28 bytes)
  [ ... ]                    Name table (length-prefixed UTF-8 strings)
  [ ... ]                    XALZ compressed assembly data
```

Offsets after the header depend on the counts in that APK; the concrete byte offsets shown in older
revisions of this doc came from one sample APK and are not constants.

#### Format differences (v1 vs v2)

| Feature | v1 | v2 |
|---------|----|----|
| Location in APK | `assemblies/assemblies.*.blob` | `lib/arm64-v8a/libassemblies.arm64-v8a.blob.so` |
| Container | Raw blob | ELF binary with `payload` section |
| XABA version | `1` | `2` (with flags in high bits) |
| Header field 5 | `store_id` | `index_byte_size` |
| Data layout order | header, local entries, hash index | header, hash index, local entries, name table |
| Hash index entries | 20 bytes (hash64 + mapping + local_idx + store_id) | 12 bytes (hash64 + mapping) |
| Local entry size | 24 bytes | 28 bytes (index prefix + 24 bytes) |
| Name resolution | Manifest file (`assemblies.manifest`) | Inline name table (length-prefixed strings) |
| Assembly data | Raw or XALZ compressed | XALZ compressed |

#### Files changed

**`AssemblyStore/AssemblyStoreReader.cs`**
- Accepts v2 version numbers (base version extracted from low byte, flags in high bits)
- Reads v2 header (5th field is `index_byte_size` instead of `store_id`)
- V2 read order: hash index first, then local entries (opposite of v1)
- Reads v2 global index (12-byte entries instead of 20-byte)
- Reads v2 name table (length-prefixed UTF-8 strings after local entries)
- Rejects truncated name/data reads and payload ranges that exceed the embedded store bounds

**`AssemblyStore/AssemblyStoreAssembly.cs`**
- Resolves v2 hash-index mapping indices against the mapping index stored in each local descriptor (not by assuming the mapping index is a descriptor array position)
- Validates the v2 index byte-size field against the declared 12-byte index entry count
- Reads v2 local entries (28 bytes: mapping index + offset + size + reserved)
- Validates XALZ headers and decompressed sizes before allocating output buffers
- Requires the LZ4 decoder to produce the exact declared output length

**`AssemblyStore/AssemblyStoreHashEntry.cs`**
- Added v2 constructor for 12-byte entries (hash64 + mapping_index)

**`AssemblyStore/AssemblyStoreExplorer.cs`**
- Added `ReadStoreSetFromArchiveElfFormat()` — searches the ARM64 APK for `lib/arm64-v8a/libassemblies.*.blob.so` entries
- Added `ExtractElfPayload()` — validates ELF64 section-table, string-table, and payload ranges before extracting the `payload` section containing the XABA data
- Falls back to ELF format when no `assemblies/*.blob` entries are found

### Split APK Support

The Play Store version of Stardew Valley uses split APKs:

- `base.apk` — Java/Kotlin code, no .NET assemblies
- `split_config.arm64_v8a.apk` — native libs and .NET assembly blob
- `split_content.apk` — game assets (Content/)

**`Launcher/Tool/GameApkTool.cs`**
- Added `Arm64ApkPath` property — locates the arm64 split APK via `SplitSourceDirs`

**`Launcher/Game/GameAssemblyManager.cs`**
- `VerifyAssemblies()` now falls back to `Arm64ApkPath` when the base APK contains no assemblies

### Minor Fixes

- Stardew activity rewriting now fails the clone operation if the expected public static `MainActivity.instance` field is missing or incompatible; failed rewrites are not recorded as successful clones.
- `SMAPIActivity.OnCreate()` forwards the supplied saved-instance-state bundle to the Android base activity.
- Runtime integration validates the Stardew `MainActivity.instance` field and the `StardewModdingAPI.Program.Main` entry point before invoking them.
- The Harmony storage-migration patch now fails with a clear missing-method error if the expected Stardew target is absent.
- The game assembly is read into memory and written back using its explicit extracted-file path, avoiding an implicit Cecil output-path assumption.

**`Launcher/Launcher.csproj`**
- `RestoreDotnetTools` target — runs `dotnet tool restore` before Restore, skipped when `Configuration` is `Dev`

---

## Troubleshooting

### `error MSB4036: The "RuntimeConfigParserTask" task was not found`

This is a known issue with Android SDK 35.0.105 on .NET 9. The workaround is already applied:

```xml
<GenerateRuntimeConfigurationFiles>false</GenerateRuntimeConfigurationFiles>
```

### `error CS1705: Assembly uses System.Runtime Version=9.0.0.0`

The game DLLs target .NET 9. Make sure the project targets `net9.0-android` and the `NoWarn` includes `CS1705`.

### `error NETSDK1139: The target platform identifier android was not recognized`

The Android workload is not installed. Run `dotnet workload install android`.

### `HarmonyException: Cannot create an instance of System.Reflection.Emit.LocalBuilder`

The Harmony/MonoMod libraries are not .NET 9 compatible. Replace `SharedLibs/` with .NET 9-compatible builds (see step 3). Also ensure the custom Mono runtime is installed in the SDK pack (see step 2).

### `dotnet tool restore` fails during build

The `RestoreDotnetTools` target runs `dotnet tool restore` only for non-Dev configurations. The tool
restore is for development tooling and is not required for the build; a failure surfaces as a build
error only outside `Dev`.

### `ArgumentOutOfRangeException` during assembly cloning

The v2 assembly store format reads data in a different order than v1 (hash index before local entries). Ensure the `AssemblyStoreReader` uses the correct read order for v2.

### App aborts on launch: `mono_runtime_class_init_full` / `FileNotFoundException: System.Private.CoreLib`

The APK was built with `AndroidEnableAssemblyCompression=False`. Keep both assembly-store properties
at their SDK default `True` (see "Assembly store settings" above).

### Game crashes at startup after a .NET SDK update

The custom `libmonosgen-2.0.so` was copied into the wrong runtime pack. It must go into
`Microsoft.NETCore.App.Runtime.Mono.android-arm64/9.0.14` only — an SDK update that installs a newer
9.0.x or 10.x pack means the custom native library is no longer the one being packaged. Restore
`9.0.14` (see step 2) or rebuild the custom runtime for the new pack.

### Mods load but log `Broken code in ... (no such method)`

The APK was built with `AndroidUseAssemblyStore=False`, so the launcher's DLLs were never extracted
into `Stardew Assemblies` and SMAPI can't resolve BCL references. Rebuild with the default `True` and
launch once so `GameCloner` re-extracts the assemblies (it re-runs when the launcher build code changes).
