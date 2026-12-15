# Dojin-Kuroko Technical Specification (`SPEC.md`)

- **Project**: `dojin-kuroko`
- **Status**: Draft v0.1
- **Core Runtime**: C# / .NET 9+ (NativeAOT single-binary target for lightweight VMs)
- **Primary Exporters (v1)**: Unity (`UPM Runtime + JSON`) & HTML5/Web (`Static Player + itch.io butler`)
- **Planned Exporters (v2)**: RPG Maker MZ (`data/*.json`), Ren'Py (`.rpy`), Godot (`.tscn`)

---

## 1. Design Goals & Non-Goals

### Goals
1. **Lightweight VM Ready**: The core CLI and MCP/ACP server run as a low-memory, zero-runtime-dependency native binary on small CPU-only VMs or containers.
2. **BYOM (Bring Your Own Model)**: Zero bundled model weights or NSFW assets. All inference (LLM, Image, TTS, Music) is delegated to pluggable HTTP provider adapters.
3. **Zero-Drift Unity Integration**: Share C# `Game IR` models between Core and the Unity UPM Runtime (`com.dojin-kuroko.runtime`) so Unity scenes/prefabs are never corruptly edited by AI.
4. **Incremental Regeneration**: Every generated asset is indexed by a deterministic SHA-256 content hash of its generation parameters (`assets/manifest.json`).
5. **Agent-First Interoperability**: First-class support for **MCP (stdio & Streamable HTTP)**, **ACP** (e.g., `muse.ai` and ACP-compatible clients), and **Agent Skills (`skills/SKILL.md`)**.

### Non-Goals
- Hosting or distributing AI model weights.
- Generating raw Unity `.unity` YAML scenes or `.meta` files directly.
- Bypassing platform content policies or automating store submissions requiring manual legal review (DLsite/FANZA/Steam).

---

## 2. System Architecture

### 2.1 Solution & Package Structure
```text
dojin-kuroko/
├── src/
│   ├── DojinKuroko.Core/           # Shared Game IR models, validator, hash cache, pipeline (netstandard2.1 + net9.0)
│   ├── DojinKuroko.Providers/      # ILlmProvider, IImageProvider, ITtsProvider, IMusicProvider
│   ├── DojinKuroko.Exporters/      # IExporter: UnityExporter, Html5Exporter, ItchDeployer (butler)
│   ├── DojinKuroko.Server/         # MCP (stdio / Streamable HTTP) + ACP adapter layer
│   └── DojinKuroko.Cli/            # NativeAOT CLI binary (`kuroko`)
├── unity-runtime/                  # UPM Package (com.dojin-kuroko.runtime) referencing Core IR models
├── web-runtime/                    # Zero-dependency Vanilla JS/HTML/CSS player for HTML5 & itch.io
├── schemas/game-ir.schema.json     # Canonical JSON Schema (Draft 2020-12)
└── skills/SKILL.md                 # Agent workflow skill
```

> **Multi-Targeting Note**: `DojinKuroko.Core` targets `netstandard2.1` (for Unity UPM compatibility) alongside `net9.0` (for NativeAOT CLI/Server), using `System.Text.Json` source generation for AOT-safe serialization.

---

## 3. BYOM Provider Interfaces

All providers are configured via `kuroko.providers.yaml` with environment variable interpolation (e.g., `${COMFYUI_URL}`). Three execution bindings are supported so both GPU workstations and constrained AI sandboxes work seamlessly:

1. **`http`**: Resident local/remote HTTP APIs (OpenAI-compatible LLM, ComfyUI, Irodori-TTS HTTP, ACE HTTP).
2. **`cli-oneshot`**: Pre-installed lightweight CPU CLIs (e.g., `irodori-cpu`, `anima-cpu`, `llama-cli`, `sd`, `fluidsynth`) spawned per task and exited immediately to free RAM.
3. **`agent-tool` (Host-Delegated)**: `dojin-kuroko` emits structured `PendingTask` entries over MCP; the host AI agent (e.g., Muse.ai native image gen, Gemini, Claude) generates the asset using its own built-in tools and registers the output file via `kuroko_register_asset`.

| Interface | Default v1 Adapter | Protocol / Notes |
|---|---|---|
| `ILlmProvider` | `OpenAiCompatProvider` / `agent-tool` | `/v1/chat/completions` (`llama.cpp`, Ollama, vLLM, LM Studio) or host AI |
| `IImageProvider` | `ComfyUiProvider` / `agent-tool` / `cli-oneshot` | ComfyUI workflow injection, Muse built-in image gen, or `anima-cpu` / `sd.cpp` |
| `ITtsProvider` | `IrodoriTtsProvider` / `cli-oneshot` | Irodori-TTS HTTP or `irodori-cpu` / `piper` / `kokoro` / VOICEVOX CPU |
| `IMusicProvider` | `AceMusicProvider` / `fluidsynth-midi` | ACE / ACE-Step HTTP or zero-GPU MIDI+FluidSynth |

### Post-Processing
- Audio normalization, silence trimming, and `.wav -> .ogg` conversion delegate to `ffmpeg` (optional external CLI on the VM) so Core stays NativeAOT-compatible and dependency-free.

### 3.1 VM-Adaptive Execution Profiles & `kuroko doctor`
Cloud AI sandboxes vary drastically in free RAM, swap availability, and root `tmpfs` limits (for example, ~0.46 GiB free RAM with no swap on ultra-constrained VMs vs. ~8.5 GiB free RAM with a small `tmpfs` root on mid-sized CPU VMs).

`dojin-kuroko` ships 4 reference profiles under `profiles/`:

| Profile | Target Free RAM | Execution Mode | Strategy |
|---|---|---|---|
| `vm-micro` | `< 512 MiB` | `remote-only` | Core binary only (~30 MiB). Zero local inference to guarantee no OOM kills. |
| `vm-compact` | `2–4 GiB` | `sequential` | One-shot spawn & immediate exit per task (`3B GGUF`, `Piper/Kokoro`, `FluidSynth`). |
| `vm-standard-cpu` | `8+ GiB` | `sequential` | Full local CPU pipeline (`7B GGUF`, `sd.cpp` 4-step, `Kokoro/SBV2`, `FluidSynth`/`MusicGen-Small`). Forces cache/models off `tmpfs`. |
| `gpu-full` | GPU host / remote | `parallel` | Concurrent HTTP requests to resident LLM, ComfyUI, Irodori-TTS, and ACE servers. |

- **`kuroko doctor`**: Inspects available RAM, CPU cores, swap, and disk/tmpfs constraints, then recommends the safest profile and warns if `cache_dir` sits on a `tmpfs` mount.

---

## 4. Game IR & Content-Hash Cache

Canonical schema: [`schemas/game-ir.schema.json`](../schemas/game-ir.schema.json).

### Authoring Files (Human/Agent Editable)
- `project.yaml`: Metadata, resolution, entry scene, flag definitions.
- `characters/*.yaml`: Character ID, display name, visual prompt/LoRA/expressions, TTS voice profile.
- `scenes/*.yaml`: Ordered list of typed nodes (`bg`, `sprite`, `cg`, `say`, `choice`, `set_flag`, `jump`, `bgm`, `se`, `wait`).

### Compilation & Cache
1. `kuroko validate` merges YAML files into a single validated `game.ir.json` and checks referential integrity (all `character_id`, `expression`, `scene_id`, `flag` references).
2. Each required asset computes:
   `hash = SHA256(provider_id + normalized_params_json)`
3. `assets/manifest.json` maps `asset_id -> { hash, path, format, updated_at }`.
4. Only missing or hash-mismatched assets are queued to Providers during `kuroko generate`.

---

## 5. Exporters (v1)

### 5.1 Unity Exporter (`export_unity`) + UPM Runtime
- **Output Directory (`dist/unity/`)**:
  - `game.ir.json` (compiled, validated IR)
  - `assets/images/*.png|webp`
  - `assets/audio/voices/*.ogg`
  - `assets/audio/bgm/*.ogg`
  - `assets/audio/se/*.ogg`
  - `kuroko-bundle.json` (bundle version & checksums)
- **Unity Side (`unity-runtime/` — `com.dojin-kuroko.runtime`)**:
  - `Runtime/`: Loads `game.ir.json` from `StreamingAssets/DojinKuroko/` (or Addressables), renders backgrounds/sprites/CGs, plays synchronized Irodori-TTS voices and looping ACE BGM, handles choices, flag state, and JSON save/load slots.
  - `Editor/`: One-click importer (`Tools > Dojin-Kuroko > Import Bundle`) that copies the bundle and applies Texture (`Sprite (2D and UI)`) and AudioClip (`Vorbis` / `Streaming`) import settings automatically.

### 5.2 HTML5 Exporter (`export_html5`) + itch.io Deploy (`deploy_itch`)
- Copies `web-runtime/` (`index.html`, `player.js`, `style.css`), `game.ir.json`, and normalized assets into `dist/html5/`.
- Self-contained static bundle: open locally or zip directly for itch.io HTML5 embed.
- `deploy_itch` wraps itch.io's official `butler` CLI (`butler push <dir> <user/game:channel>`) with dry-run support.

---

## 6. MCP & ACP Server Specification

- **Transports**:
  - `stdio` (local agent clients: Antigravity, Claude Desktop, Cursor)
  - `Streamable HTTP` (remote lightweight VM deployment)
  - **ACP Adapter**: Thin translation layer for ACP-compatible clients (such as `muse.ai`; exact client handshake details to be verified against the latest upstream ACP / `muse.ai` documentation during implementation).

### Exposed Tools (v1)
1. `project_init(name, lang, resolution)`
2. `project_validate(project_dir)`
3. `character_upsert(project_dir, character_yaml)`
4. `scene_upsert(project_dir, scene_id, scene_yaml)`
5. `asset_generate_batch(project_dir, kinds[], max_parallel)`
6. `export_unity(project_dir, out_dir)`
7. `export_html5(project_dir, out_dir)`
8. `deploy_itch(dist_dir, itch_target, dry_run)`

---

## 7. Security & OSS Governance

- **Path Traversal Prevention**: All MCP/ACP file operations are strictly sandboxed within the configured `project_dir` root.
- **Secret Isolation**: Provider API keys and `BUTLER_API_KEY` are read exclusively from environment variables and never written into `game.ir.json` or exported bundles.
- **GitHub AUP Compliance**: Sample fixtures in this repository use SFW placeholder scenes only.
