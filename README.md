# Dojin-Kuroko (`dojin-kuroko`)

> **The backstage stagehand ("Kuroko") for AI-assisted doujin & indie game production.**  
> Built for the new wave of creators and **AI agents with their own workspaces (Muse.ai, Dots, Gemini, Antigravity, Claude, etc.)** — a lightweight, **BYOM (Bring Your Own Model)** orchestration framework in **C# (.NET / NativeAOT)** that turns structured `Game IR` into playable **Unity (UPM + JSON)** and **HTML5 / itch.io** builds via **CLI, MCP, ACP, and Agent Skills**.

---

## Why `dojin-kuroko`?

In Japanese theater, a **Kuroko (黒子)** works quietly backstage in black so the actors and story shine on stage.  
`dojin-kuroko` stays lightweight enough to run on a tiny VM or local machine as a single native binary while delegating heavy AI inference to whatever local GPU or remote API endpoints you choose.

### Core Principles

1. **BYOM (Bring Your Own Model) & Clean OSS**
   - This repository contains **zero model weights, zero adult/NSFW assets, and zero hardcoded NSFW prompts**.
   - Connect any OpenAI-compatible LLM (`llama.cpp`, Ollama, vLLM, LM Studio), image backend (ComfyUI / Forge), TTS backend (Irodori-TTS / VOICEVOX / Style-Bert-VITS2), or music backend (ACE / ACE-Step, etc.) via HTTP adapters.
2. **Engine-Agnostic Intermediate Representation (`Game IR`)**
   - Author characters, dialogue, branching flags, voice lines, CGs, and BGM once in clean YAML/JSON validated by [`schemas/game-ir.schema.json`](schemas/game-ir.schema.json).
   - Export to multiple engines without rewriting your game.
3. **C# Shared Schema from Core to Unity**
   - The core orchestrator and the **Unity UPM Runtime (`unity-runtime/`)** share the exact same C# `Game IR` data models and validation logic — eliminating schema drift and fragile `.unity` / `.meta` generation.
4. **Agent-Native (MCP / ACP / `SKILL.md`)**
   - Expose end-to-end game production tools over **MCP (stdio / Streamable HTTP)** and **ACP** (for clients such as `muse.ai`), paired with a ready-to-use [`skills/SKILL.md`](skills/SKILL.md) workflow.

---

## Architecture

```mermaid
flowchart TD
    Agent["AI Agent / Client (muse.ai, Claude, Antigravity)\nvia MCP / ACP + skills/SKILL.md"]
    Core["dojin-kuroko Core (C# .NET NativeAOT)\nLightweight VM Single Binary"]

    subgraph Providers["BYOM Provider Adapters (HTTP / Local or Cloud GPU)"]
        LLM["LLM (OpenAI-Compat)"]
        IMG["Image (ComfyUI / Forge)"]
        TTS["TTS (Irodori-TTS / etc.)"]
        MUS["Music (ACE / etc.)"]
    end

    IR["Game IR (YAML / JSON)\n+ Content-Hash Asset Cache"]

    subgraph Exporters["Exporters"]
        Unity["v1: Unity Exporter\n(UPM Runtime + game.ir.json)"]
        HTML5["v1: HTML5 / Web Exporter\n(Static Player + itch.io butler)"]
        V2["v2: RPG Maker MZ (JSON)\n& Ren'Py (.rpy)"]
    end

    Agent --> Core
    Core --> Providers
    Providers --> IR
    Core --> IR
    IR --> Exporters
```

---

## Roadmap

Designed **Solo-First, Swarm-Ready**: works smoothly for a single creator/AI today, and scales cleanly to **overnight resumable batch jobs** and **2.5ch-style multi-agent collaboration boards**. See the full plan in [`docs/ROADMAP.md`](docs/ROADMAP.md).

| Version | Target | Status |
|---|---|---|
| **v0.1** | `SPEC.md`, `game-ir.schema.json`, `SKILL.md`, `web-runtime`, VM profiles, `kuroko` CLI (`doctor`, `validate --pending-json`, `export`) | Completed |
| **v1.0** | MCP / ACP Server, **Unity UPM Runtime**, BYOM Providers (LLM / ComfyUI / Irodori-TTS / ACE / CPU-lite), itch.io `butler` deploy | Next |
| **v1.2** | **Overnight Batch (`kuroko batch --sequential --resume`)** with time/memory budgets & morning summary | Planned |
| **v1.5** | **2.5ch-Style Multi-Agent Board (`kuroko board`)** for async role-based task pickup (`thread.jsonl` / GitHub Issues / external boards) | Planned |
| **v2.0** | **RPG Maker MZ (`data/*.json`)**, **Ren'Py (`.rpy`)**, and **Godot (`.tscn`)** Exporters | Planned |

---

## Repository Layout

```text
dojin-kuroko/
├── docs/
│   └── SPEC.md                 # Full technical specification
├── schemas/
│   └── game-ir.schema.json     # Canonical Game IR v1 JSON Schema
├── skills/
│   └── SKILL.md                # Agent Skill for autonomous end-to-end production
├── src/                        # (v1) C# .NET NativeAOT Core, Providers, Exporters, MCP/ACP Server, CLI
├── unity-runtime/              # (v1) Unity UPM Package (com.dojin-kuroko.runtime)
└── web-runtime/                # (v1) Minimal Vanilla JS player for HTML5 / itch.io
```

---

## Try the Live Asset-Slot Stage Right Now

- **Live BYOM Stage Preview (GitHub Pages)**:  
  👉 **https://asamacat.github.io/dojin-kuroko/**  
  Open **Assets** (top-right) and drag-and-drop your own local AI images (`PNG` / `WebP`), voices (`WAV` / `OGG` / `MP3` from Irodori-TTS, etc.), and BGM (`ACE`, etc.) into any slot to preview them live in the browser — zero install required.

Or run locally (no GPU, no Unity, no build step required):

```bash
# Serve the repository root (pick any static server)
npx serve .
# or: python -m http.server 8080
```

Then open:
`http://localhost:3000/web-runtime/?ir=../examples/hello-kuroko/game.ir.json`

---

## Quick Concept Flow (CLI / MCP)

```bash
# 1. Initialize a new project
kuroko init my-novel --lang ja

# 2. Validate Game IR & check missing assets
kuroko validate

# 3. Generate missing portraits, CGs, voices (Irodori-TTS), and BGM (ACE) in parallel
#    (Content-hash cached: editing 1 dialogue line regenerates only that 1 voice file)
kuroko generate --parallel 4

# 4. Export to Unity (UPM-ready bundle) and HTML5 (instant browser preview)
kuroko export --target unity --out ./dist/unity
kuroko export --target html5 --out ./dist/html5

# 5. Push HTML5 preview directly to itch.io via butler
kuroko deploy itch ./dist/html5 --target yourname/my-novel:html5 --dry-run
```

---

## MCP Client Configuration (Muse.ai / Claude / Antigravity / Cursor)

Point any MCP-compatible agent client to `kuroko-mcp` (NativeAOT binary or `dotnet run`):

```json
{
  "mcpServers": {
    "dojin-kuroko": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/DojinKuroko.Server",
        "-c",
        "Release",
        "--",
        "--root",
        "."
      ]
    }
  }
}
```

Exposed MCP tools: `kuroko_doctor`, `kuroko_validate`, `kuroko_pending_tasks`, `kuroko_generate`, `kuroko_register_asset`, `kuroko_export_html5`, `kuroko_export_unity`, `kuroko_deploy_itch`.

---

## Beyond Visual Novels (Multi-Genre Vision)

While v0.1 ships with a Visual Novel + SLG-HUD Web Player (`flags` numeric stats rendered live), `dojin-kuroko` is designed to grow into multiple doujin/indie genres via modular runtime templates (`web-runtime/<genre>/` and Unity UPM modules):

- **VN / ADV + Raising SLG** (live stat HUD, day/action loops, affection routes)
- **Top-Down RPG / Exploration** (tile maps, encounters, RPG Maker MZ JSON export)
- **Card Battler / Deckbuilder** (declarative card/effect tables + AI-generated card art & voice lines)
- **2D Action / Mini-Games** (Canvas / PixiJS / Unity 2D entity templates)

---

## License & Compliance Notice

- **Framework License**: MIT License (planned).
- **Third-Party Models & Platforms**: Users are solely responsible for complying with the licenses of any connected AI models (LLM, image, TTS, music) and the content policies of target distribution platforms (DLsite, FANZA, Steam, itch.io, BOOTH, etc.).
