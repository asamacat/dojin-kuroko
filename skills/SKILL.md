---
name: dojin-kuroko
description: Orchestrate end-to-end indie/doujin game production using the dojin-kuroko framework (Game IR authoring, BYOM asset generation via LLM/ComfyUI/Irodori-TTS/ACE, Unity UPM & HTML5 export, and itch.io butler deployment) via CLI, MCP, or ACP.
---

# Dojin-Kuroko Agent Skill

Use this skill when an agent is tasked with planning, authoring, generating assets for, validating, building, or deploying a game project powered by **`dojin-kuroko`**.

## Core Rules (Always Follow)

1. **Game IR Is the Single Source of Truth**: Never hand-edit exported Unity `.unity` scenes, `.meta` files, or compiled `dist/` bundles. Always modify `project.yaml`, `characters/*.yaml`, and `scenes/*.yaml`, then re-run validation and export.
2. **Respect Content-Hash Caching**: Before regenerating assets, run `project_validate` / `kuroko validate` to inspect which asset hashes are actually dirty. Avoid regenerating unchanged voices, CGs, or BGM.
3. **Character Consistency First**: Define every recurring character in `characters/<id>.yaml` (base visual prompt, LoRA weights, expression presets, TTS speaker ID, tone/speech guidelines) **before** generating any scene dialogue or sprites.
4. **BYOM & License Hygiene**: Do not hardcode model credentials or private endpoints into tracked YAML files; reference environment variables or local provider profiles. Verify that the user's chosen TTS/Music/Image models allow their intended distribution (personal vs. commercial).
5. **No Blind Deploys**: Always run `project_validate` and confirm zero broken references (`character_id`, `asset_id`, `jump` target, missing audio) before calling `export_unity`, `export_html5`, or `deploy_itch`.

---

## Standard End-to-End Production Workflow

Follow these 6 phases in order. Pause for user review at **Phase 2** (outline/characters) and **Phase 6** (before public deploy).

### Phase 1: Environment Check (`kuroko doctor`) & Project Initialization
- **Always run `kuroko doctor` first** to measure free RAM, CPU cores, swap, and disk/`tmpfs` limits.
- Select the matching profile from `profiles/` (`vm-micro`, `vm-compact`, `vm-standard-cpu`, or `gpu-full`) so the sandbox never hits an OOM kill or fills a small `tmpfs` root.
- Call `project_init` (or `kuroko init`) with title, resolution (default `1920x1080`), primary language, and target exporters (`unity`, `html5`).
- Verify provider connectivity (`llm`, `image`, `tts`, `music`) in `kuroko.providers.yaml`.

### Phase 2: World & Character Definition
- Draft the story outline, flag table (e.g., affection points, route flags), and ending conditions.
- Register each character via `character_upsert`:
  - `id`, `display_name`, `speech_style`
  - `image_profile`: base prompt, negative prompt, LoRA list, seed strategy, expression map (`neutral`, `happy`, `angry`, `blush`, etc.)
  - `voice_profile`: provider (`irodori-tts`, etc.), speaker/reference ID, default emotion/speed
- **Checkpoint**: Present the character sheet and scene list to the user for approval before bulk generation.

### Phase 3: Scenario Authoring (`Game IR`)
- Write scenes incrementally using `scene_upsert` conforming strictly to `schemas/game-ir.schema.json`.
- Keep each scene focused (typically 30–120 nodes).
- Use explicit node types: `bg`, `sprite`, `cg`, `say`, `choice`, `set_flag`, `jump`, `bgm`, `se`, `wait`.
- Run `project_validate` after every scene to verify:
  - All `character_id` and `expression` keys exist.
  - All `jump` targets and `choice` branches resolve to valid scene/node IDs.
  - No unreachable dead-end scenes.

### Phase 4: Parallel Asset Generation (BYOM)
- Call `asset_generate_batch` (or `kuroko generate`) in dependency order:
  1. **Characters & Backgrounds** (ComfyUI / Forge) — generate base sprites and expression variants first.
  2. **Event CGs** — reuse character LoRAs and consistent style tags.
  3. **Voices** (Irodori-TTS) — synthesize per `say` node where `voice.enabled == true`, keyed by content hash of `(speaker_id + text + emotion)`.
  4. **Music & SE** (ACE / ACE-Step) — generate loopable BGM tracks referenced by `bgm` nodes.
- If a specific asset looks or sounds off, adjust only its prompt/seed/emotion in `Game IR` and re-run `asset_generate_batch` (cached assets remain untouched).

### Phase 5: Build & Local Verification
- Run `export_html5` first to produce a lightweight static web build (`dist/html5/`) runnable without Unity Editor.
- Verify playback (dialogue progression, sprite swaps, voice sync, BGM loop, choices, save/load).
- Run `export_unity` to produce the UPM-compatible asset + `game.ir.json` bundle (`dist/unity/`).

### Phase 6: Deployment (Optional — Confirm Before Public Push)
- For **itch.io**: confirm target channel (`user/game:html5`) and visibility (draft vs. public) with the user, then invoke `deploy_itch` (`butler push`).
- For **Unity / DLsite / FANZA / Steam**: hand off `dist/unity/` to the Unity project with `com.dojin-kuroko.runtime` installed for final UI polish, platform packaging, and store compliance review.

---

## MCP / ACP Tool Quick Reference

| Tool | Purpose |
|---|---|
| `project_init` | Scaffold a new `dojin-kuroko` workspace |
| `project_validate` | Validate `Game IR` against JSON Schema + check references & dirty asset hashes |
| `character_upsert` | Create or update a character profile (visual + TTS settings) |
| `scene_upsert` | Create or update a scene node graph |
| `asset_generate_batch` | Generate missing/dirty images, voices, and music in parallel |
| `export_unity` | Build Unity UPM-compatible `game.ir.json` + normalized assets |
| `export_html5` | Build standalone static HTML5 player bundle |
| `deploy_itch` | Push HTML5 or desktop build to itch.io via `butler` |
