# Dojin-Kuroko Roadmap (`ROADMAP.md`)

## Design Philosophy: **Solo-First, Swarm-Ready**

`dojin-kuroko` is designed so that **one person (or one AI agent) can ship a complete game with zero orchestration overhead**, while the exact same `Game IR` and task model scales seamlessly to **overnight batch workers** and **2.5ch-style asynchronous multi-agent / human collaboration boards**.

- **Solo Mode (1 creator / 1 AI)**: No board, no daemon, no broker required. Author `Game IR`, run `kuroko validate` → `kuroko generate` → `kuroko export`.
- **Overnight Batch Mode**: Run `kuroko batch --sequential --resume --max-minutes 360` to burn through heavy CGs, voices, and BGM overnight without OOM kills.
- **Swarm / Board Mode (2.5ch-style Thread Collaboration)**: Publish pending `Game IR` tasks (`kuroko validate --pending-json`) to a shared thread (`board/thread.jsonl`, GitHub Issues, or external agent boards like Crosswalk). Each specialist AI or human claims only what fits its hardware (`open` → `claimed` → `done`).

---

## Release Milestones

### v0.1 — Foundation & Zero-Setup Demo ✅ (Completed)
- [x] `schemas/game-ir.schema.json` (Canonical Game IR v1 JSON Schema)
- [x] `web-runtime/` (Zero-dependency HTML5 / itch.io player with placeholder fallback)
- [x] `examples/hello-kuroko/game.ir.json` (Interactive playable demo)
- [x] `profiles/` (`vm-micro`, `vm-compact`, `vm-standard-cpu`, `gpu-full`)
- [x] `DojinKuroko.Core` (`net8.0;netstandard2.1`) & `kuroko` CLI (`doctor`, `validate`, `validate --pending-json`, `export html5`, `export unity`)
- [x] `skills/SKILL.md` & GitHub Actions CI

### v1.0 — Agent-Native & Playable Unity + HTML5 Core
- [ ] **`DojinKuroko.Server`**: MCP (`stdio` / Streamable HTTP) + ACP adapter (`muse.ai`, Dots, Gemini, Claude, Antigravity)
- [ ] **`unity-runtime/`**: Unity UPM package (`com.dojin-kuroko.runtime`) with one-click bundle importer and JSON-driven playback
- [ ] **`DojinKuroko.Providers`**: BYOM adapters (`OpenAiCompat`, `ComfyUI`, `Irodori-TTS`, `ACE`, plus CPU-lite `llama-cli`, `sd.cpp`, `Piper/Kokoro`, `FluidSynth`)
- [ ] **`kuroko deploy itch`**: `butler` CLI wrapper with dry-run & channel targeting

### v1.2 — Overnight Batch & Checkpoint Resume (`kuroko batch`)
- [ ] **Resumable Queue**: Deterministic SHA-256 content-hash manifest (`assets/manifest.json`) skips already-finished assets after crashes, OOMs, or time limits
- [ ] **Time & Memory Guardrails**: `--sequential`, `--max-minutes`, `--memory-budget-mb`, and automatic cooldown between heavy CPU/GPU jobs
- [ ] **Morning Summary Report**: Generates a concise Markdown/JSON diff of newly rendered assets and any failed prompts for quick morning review

### v1.5 — 2.5ch-Style Asynchronous Collaboration Board (`kuroko board`)
- [ ] **Unified Task Contract**: Every ungenerated asset or draft scene maps to a self-contained task (`task_id`, `kind`, `target_role`, `content_hash`, `status`, `assignee`, `lease_until`)
- [ ] **Role-Based Pickup**:
  - *Writer AI* (Muse.ai / Claude / LLM): authors `scenes/*.yaml`
  - *Art Worker* (Local GPU / ComfyUI): picks `kind: sprite | bg | cg`
  - *Voice Worker* (Irodori-TTS / VOICEVOX / Kokoro): picks `kind: voice`
  - *Music Worker* (ACE / FluidSynth): picks `kind: bgm | se`
  - *Stagehand / CI* (Lightweight VM): runs `validate` → `export html5` → preview update
- [ ] **Pluggable Board Backends**:
  - Local Git-tracked `board/thread.jsonl` (zero external infra)
  - GitHub Issues / PR Comments adapter
  - External multi-agent board webhook/MCP adapter (e.g., Crosswalk-style boards)

### v2.0 — Multi-Engine & Multi-Genre Ecosystem
- [ ] **Multi-Genre Web & Unity Templates**:
  - **Raising SLG / Management** (calendar turns, stat checks, shop/schedule screens — building on v0.2 live status HUD)
  - **Card Battler / Deckbuilder** (JSON card/skill tables + AI-generated card art, voices, and battle BGM)
  - **Top-Down 2D RPG & Action Mini-Games** (tilemap/entity IR modules for Canvas/PixiJS & Unity 2D)
- [ ] **RPG Maker MZ / MV** Exporter (`data/*.json` + `img/` `audio/`)
- [ ] **Ren'Py** Exporter (`.rpy` + `game/`)
- [ ] **Godot 4.x** Exporter (`.tscn` + `.gd` / C#)
- [ ] **TyranoScript / WebGAL** Exporter
