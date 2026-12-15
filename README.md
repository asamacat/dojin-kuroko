<div align="center">

<img src="docs/assets/logo.webp" alt="dojin-kuroko — The behind-the-scenes toolkit for creators" width="480" />

**Local-first, BYOM game production pipeline for solo creators and AI agents.**

[![CI](https://github.com/asamacat/dojin-kuroko/actions/workflows/ci.yml/badge.svg)](https://github.com/asamacat/dojin-kuroko/actions/workflows/ci.yml)
[![Pages](https://github.com/asamacat/dojin-kuroko/actions/workflows/pages.yml/badge.svg)](https://asamacat.github.io/dojin-kuroko/)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![.NET 8](https://img.shields.io/badge/.NET-8.0%20NativeAOT-512bd4.svg)](DojinKuroko.sln)

[Live Asset Stage](https://asamacat.github.io/dojin-kuroko/) · [SPEC](docs/SPEC.md) · [Roadmap](docs/ROADMAP.md) · [Agent Skill](skills/SKILL.md)

</div>

---

`dojin-kuroko` compiles a single engine-agnostic JSON/YAML source (`Game IR`) into playable **HTML5 / itch.io** and **Unity (UPM + JSON)** builds. It runs as a single NativeAOT binary (~30 MiB RAM) so it works on anything from a 512 MiB cloud AI sandbox to a local GPU workstation.

No bundled weights. No hardcoded prompts. Bring your own LLM, image generator, TTS, and music backend — or drop local files straight into the browser stage.

---

## Live Stage (Zero Install)

Open **[asamacat.github.io/dojin-kuroko](https://asamacat.github.io/dojin-kuroko/)**, click **Assets**, and drop local `PNG`/`WebP` images or `WAV`/`OGG`/`MP3` audio into any background, sprite, BGM, or voice slot to preview immediately.

---

## Quick Start

```bash
# 1. Inspect host RAM, CPU, swap, and tmpfs to pick a safe profile
dotnet run --project src/DojinKuroko.Cli -c Release -- doctor

# 2. Validate Game IR and inspect ungenerated assets (JSON task queue)
dotnet run --project src/DojinKuroko.Cli -c Release -- validate examples/hello-kuroko/game.ir.json --pending-json

# 3. Generate missing assets via your own CLI/HTTP providers (or a VM profile)
dotnet run --project src/DojinKuroko.Cli -c Release -- generate examples/hello-kuroko/game.ir.json \
  --profile vm-micro \
  --cmd-voice "irodori-cpu --text {prompt} --out {out}"

# 4. Export playable HTML5 or Unity UPM bundle
dotnet run --project src/DojinKuroko.Cli -c Release -- export html5 examples/hello-kuroko/game.ir.json --out dist/html5
dotnet run --project src/DojinKuroko.Cli -c Release -- export unity examples/hello-kuroko/game.ir.json --out dist/unity

# 5. Deploy HTML5 build to itch.io via butler
dotnet run --project src/DojinKuroko.Cli -c Release -- deploy itch dist/html5 --target user/game:html5 --dry-run
```

---

## Execution Profiles

Built around real-world memory and `tmpfs` constraints of modern AI sandboxes and local rigs:

| Profile | Target Free RAM | Mode | Intended Backends |
|---|---|---|---|
| [`vm-micro`](profiles/vm-micro.yaml) | `< 512 MiB` | `sequential` | Host AI built-in tools (`agent-tool`) + lightweight CPU CLIs (`irodori-cpu`, `anima-cpu`) |
| [`vm-compact`](profiles/vm-compact.yaml) | `2–4 GiB` | `sequential` | One-shot spawn & exit (`3B GGUF`, `piper`, `fluidsynth`) |
| [`vm-standard-cpu`](profiles/vm-standard-cpu.yaml) | `8+ GiB` | `sequential` | Local CPU pipeline (`7B GGUF`, `sd.cpp` 4-step, `kokoro`, `fluidsynth`) |
| [`gpu-full`](profiles/gpu-full.yaml) | Local / Cloud GPU | `parallel (4)` | Resident OpenAI-compat LLM, ComfyUI, Irodori-TTS HTTP, ACE HTTP |

---

## MCP Server (`kuroko-mcp`)

Zero-dependency JSON-RPC 2.0 `stdio` server for Muse.ai, Dots, Claude, Gemini, Antigravity, and Cursor.

<details>
<summary>MCP client config &amp; tool list</summary>

```json
{
  "mcpServers": {
    "dojin-kuroko": {
      "command": "dotnet",
      "args": ["run", "--project", "src/DojinKuroko.Server", "-c", "Release", "--", "--root", "."]
    }
  }
}
```

| Tool | Description |
|---|---|
| `kuroko_doctor` | Measure RAM, CPU, swap, and `tmpfs`; recommend profile |
| `kuroko_validate` | Validate `game.ir.json` references and schema |
| `kuroko_pending_tasks` | Emit ungenerated asset tasks filtered by `art-worker`, `voice-worker`, `music-worker` |
| `kuroko_generate` | Run BYOM providers (`profile`, CLI templates, or HTTP endpoints) |
| `kuroko_register_asset` | Bind a host-generated file into `game.ir.json` |
| `kuroko_export_html5` | Build static HTML5 / itch.io bundle |
| `kuroko_export_unity` | Build Unity UPM-compatible JSON + checksum manifest |
| `kuroko_deploy_itch` | Push build to itch.io via `butler` (`dry_run: true` by default) |

</details>

---

## Architecture

```text
Game IR (game.ir.json)  ──▶  DojinKuroko.Core (net8.0 + netstandard2.1)
                               ├── DojinKuroko.Providers (cli-oneshot / http / agent-tool)
                               ├── DojinKuroko.Cli       (kuroko)
                               ├── DojinKuroko.Server    (kuroko-mcp)
                               └── Exporters             (HTML5 · Unity UPM · itch.io butler)
```

- **Solo-First, Swarm-Ready**: Works with a single command locally, or splits pending tasks (`art-worker` / `voice-worker` / `music-worker`) across overnight batch workers and async multi-agent boards. See [`docs/ROADMAP.md`](docs/ROADMAP.md).
- **Schema**: [`schemas/game-ir.schema.json`](schemas/game-ir.schema.json) (JSON Schema Draft 2020-12).
- **Agent Workflow**: [`skills/SKILL.md`](skills/SKILL.md).

---

## License

MIT — see [LICENSE](LICENSE). Users are responsible for complying with the licenses of connected third-party AI models and target store guidelines.
