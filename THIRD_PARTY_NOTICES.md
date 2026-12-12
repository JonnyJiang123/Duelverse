# Third-party notices

Duelverse itself is licensed under AGPL-3.0-or-later; see the root [LICENSE](LICENSE). The components below retain their own copyright notices and licenses. Release builds copy this file and the referenced notice archives into `StreamingAssets/Duelverse/notices/`.

## Unity engine and Unity packages

Duelverse is built with Unity 6000.3.30f1 under the Unity Personal license. The Unity Engine and Unity-supplied runtime files are proprietary Unity software and are not licensed under Duelverse's AGPL license. Their use and redistribution are governed by the applicable Unity Terms of Service and Engine License.

The project uses Unity packages including Addressables, AI Navigation, Burst, Cinemachine, Unity glTFast, Input System, Universal Render Pipeline, Timeline, uGUI, Visual Effect Graph, and Visual Scripting. Their package license and third-party notice files are archived under [third_party/unity-packages](third_party/unity-packages/), indexed by the [package licensing archive](third_party/unity-packages/README.md). Most Unity-authored package source is offered under the Unity Companion License or Unity Package Distribution License. `com.unity.cloud.gltfast` 6.21.0 is offered under Apache-2.0.

The archived notices include, among others, NVIDIA FXAA code in URP, Boost-licensed code in Cinemachine, and the LLVM, Mono.Cecil, musl, SLEEF, gRPC, and other components packaged with Burst. Those files contain the controlling copyright and license text.

## .NET 8 runtime

The self-contained Windows and macOS workers include the Microsoft .NET 8 runtime. The runtime is licensed under the MIT license and carries additional third-party components. The complete notices are reproduced in [third_party/dotnet-runtime-8.0/LICENSE.txt](third_party/dotnet-runtime-8.0/LICENSE.txt) and [third_party/dotnet-runtime-8.0/ThirdPartyNotices.txt](third_party/dotnet-runtime-8.0/ThirdPartyNotices.txt).

The source test suite uses Microsoft.NET.Test.Sdk 17.11.1, NUnit 3.14.0, and NUnit3TestAdapter 4.6.0. These test-only dependencies are MIT-licensed and are not bundled into the player. Their notices are retained under [third_party/dotnet-test-dependencies](third_party/dotnet-test-dependencies/).

## SQLite

The Windows builds use SQLite 3.54.1, which is dedicated to the public domain by its authors. Source provenance is recorded in [third_party/sqlite/README.md](third_party/sqlite/README.md). macOS uses the SQLite library supplied by the operating system.

## Noto Sans SC (bundled UI font)

The UI ships `client/UnityProject/Assets/Game/UI/Resources/Fonts/NotoSansSC-Regular.otf` from [Noto Sans CJK](https://github.com/notofonts/noto-cjk), copyright © 2014–2021 Adobe and Google, licensed under the [SIL Open Font License 1.1](client/UnityProject/Assets/Game/UI/Resources/Fonts/NotoSansSC-OFL.txt). Bundling this font guarantees Chinese glyph coverage on Windows, Wine, and Linux where `PingFang SC` and `Arial` are unavailable. The OFL permits embedding and redistribution, including in commercial software, provided the copyright notice and license are retained and the font is not sold by itself.

## gorilla/websocket

The Go Gateway uses `github.com/gorilla/websocket` v1.5.3, copyright 2013 The Gorilla WebSocket Authors, under the BSD 3-Clause license. The full notice is retained in [third_party/go/Gorilla-WebSocket-1.5.3-LICENSE.txt](third_party/go/Gorilla-WebSocket-1.5.3-LICENSE.txt).

## edo9300/ygopro-core

The engine submodule is [edo9300/ygopro-core](https://github.com/edo9300/ygopro-core), copyright 2019–2026 Edoardo Lolletti and contributors. It is licensed under AGPL-3.0-or-later and includes code originally licensed under MIT. The complete copyright and license notices are in [engine/ocgcore/LICENSE](engine/ocgcore/LICENSE), and the AGPL license text is in [engine/ocgcore/COPYING](engine/ocgcore/COPYING).

When distributing the engine or a covered derivative, provide the corresponding source and retain the required notices under the applicable licenses. If a modified AGPL-covered version is used to provide a network service, offer its corresponding source to users interacting with that version over the network, as required by AGPL section 13. The submodule records the exact upstream source revision used here.

## Lua

The engine includes Lua, copyright 1994–2025 Lua.org, PUC-Rio, under the MIT license. The full permission and warranty notice is retained in [lua.h](engine/ocgcore/lua/src/lua.h) in the pinned Lua submodule; retain that notice when distributing copies or substantial portions of Lua.

## Project Ignis shared Lua scripts

The shared scripts `constant.lua`, `utility.lua`, and `proc_synchro.lua` are from [ProjectIgnis/CardScripts](https://github.com/ProjectIgnis/CardScripts), revision `e2ca3cf01f464eb3b076b932ac18a606f56ceef2`. Copyright © 2020 Project Ignis contributors. They are licensed under AGPL-3.0-or-later; the [upstream copyright and license notice](https://github.com/ProjectIgnis/CardScripts/blob/e2ca3cf01f464eb3b076b932ac18a606f56ceef2/README.md#copyright-notice-and-license) and [license text](engine/ocgcore/COPYING) apply. The corresponding source is included unmodified under `content/shared/ignis/`.

## Project Ignis WindBot-Ignite

The advanced local opponent is derived from [ProjectIgnis/WindBot-Ignite](https://github.com/ProjectIgnis/WindBot-Ignite), pinned by submodule at revision `3539531b381316d1e045040c899bfa295a77a9f2`. Copyright belongs to the upstream Project Ignis contributors. WindBot-Ignite is licensed under AGPL-3.0-or-later; the upstream [LICENSE](engine/windbot-ignite/LICENSE) and [COPYING](engine/windbot-ignite/COPYING) files are retained with the submodule. `engine/Duelverse.WindBotWorker/` compiles the unmodified high-level `ExecutorBase` policy sources into the local loopback worker, with a small compatibility adapter implementing the project's prompt and authoritative-snapshot transport. Distributions containing this worker must comply with the AGPL source-offer and notice requirements.

## Quaternius model assets

The Dragon model in `Assets/Game/Monsters/PoC/Dragon/` is from Quaternius's [Animated Monster Pack](https://quaternius.com/packs/animatedmonster.html). The Wizard model and its textures in `Assets/Game/Monsters/PoC/Wizard/` are from Quaternius's [RPG Character Pack](https://quaternius.com/packs/rpgcharacters.html). Both packs are offered under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).

Additional processed monster models are derived from Quaternius's [Animated Knight Pack](https://quaternius.com/packs/knightcharacter.html), [Ultimate Animated Animal Pack](https://quaternius.com/packs/ultimateanimatedanimals.html), [Animated Dinosaur Pack](https://quaternius.com/packs/animateddinosaurs.html), [Animated Mech Pack](https://quaternius.com/packs/animatedmech.html), and [Easy Enemy Pack](https://quaternius.com/packs/easyenemy.html), each offered under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Source GLBs were obtained from the [Quaternius Showcase](https://github.com/trebeljahr/quaternius-showcase), whose code license does not apply to the models. The mech texture was resized to 1024×1024 before processing.
The flying template is also derived from the Easy Enemy Pack. The models are starter representations; where a source pack lacks a distinct motion, the template reuses another clip for that state.
