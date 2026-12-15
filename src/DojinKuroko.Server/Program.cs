using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DojinKuroko.Core.Assets;
using DojinKuroko.Core.Diagnostics;
using DojinKuroko.Core.Exporters;
using DojinKuroko.Core.Models;
using DojinKuroko.Core.Profiles;
using DojinKuroko.Core.Validation;
using DojinKuroko.Providers;

namespace DojinKuroko.Server
{
    /// <summary>
    /// Zero-dependency, NativeAOT-safe MCP stdio (JSON-RPC 2.0) server for Dojin-Kuroko.
    /// Designed to run comfortably even inside ultra-constrained AI sandboxes (< 512 MiB free RAM).
    /// </summary>
    internal static class Program
    {
        private const string ServerName = "dojin-kuroko";
        private const string ServerVersion = "0.1.0";
        private const string ProtocolVersion = "2024-11-05";

        private static string _workspaceRoot = Directory.GetCurrentDirectory();

        public static int Main(string[] args)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--root")
                    _workspaceRoot = Path.GetFullPath(args[i + 1]);
            }

            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

            string? line;
            while ((line = Console.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                JsonNode? response = HandleMessage(line);
                if (response != null)
                {
                    Console.WriteLine(response.ToJsonString());
                    Console.Out.Flush();
                }
            }

            return 0;
        }

        private static JsonNode? HandleMessage(string rawJson)
        {
            JsonNode? msg;
            try
            {
                msg = JsonNode.Parse(rawJson);
            }
            catch (Exception ex)
            {
                return MakeError(null, -32700, $"Parse error: {ex.Message}");
            }

            if (msg is not JsonObject obj)
                return MakeError(null, -32600, "Invalid Request");

            var id = obj["id"]?.DeepClone();
            var method = obj["method"]?.GetValue<string>() ?? "";
            var @params = obj["params"] as JsonObject;

            // Notifications (no id) do not receive a response
            if (id == null && method.StartsWith("notifications/", StringComparison.Ordinal))
                return null;

            try
            {
                return method switch
                {
                    "initialize" => MakeResult(id, new JsonObject
                    {
                        ["protocolVersion"] = ProtocolVersion,
                        ["capabilities"] = new JsonObject
                        {
                            ["tools"] = new JsonObject(),
                        },
                        ["serverInfo"] = new JsonObject
                        {
                            ["name"] = ServerName,
                            ["version"] = ServerVersion,
                        },
                    }),
                    "ping" => MakeResult(id, new JsonObject()),
                    "tools/list" => MakeResult(id, new JsonObject { ["tools"] = BuildToolSchemas() }),
                    "tools/call" => HandleToolCall(id, @params),
                    _ => MakeError(id, -32601, $"Method not found: {method}"),
                };
            }
            catch (Exception ex)
            {
                return MakeError(id, -32603, ex.Message);
            }
        }

        private static JsonNode HandleToolCall(JsonNode? id, JsonObject? @params)
        {
            var toolName = @params?["name"]?.GetValue<string>() ?? "";
            var args = @params?["arguments"] as JsonObject ?? new JsonObject();

            try
            {
                string output = toolName switch
                {
                    "kuroko_doctor" => ExecDoctor(),
                    "kuroko_validate" => ExecValidate(args),
                    "kuroko_pending_tasks" => ExecPendingTasks(args),
                    "kuroko_generate" => ExecGenerate(args),
                    "kuroko_register_asset" => ExecRegisterAsset(args),
                    "kuroko_export_html5" => ExecExportHtml5(args),
                    "kuroko_export_unity" => ExecExportUnity(args),
                    "kuroko_deploy_itch" => ExecDeployItch(args),
                    _ => throw new ArgumentException($"Unknown tool: {toolName}"),
                };

                return MakeResult(id, new JsonObject
                {
                    ["content"] = new JsonArray(
                        new JsonObject
                        {
                            ["type"] = "text",
                            ["text"] = output,
                        }),
                    ["isError"] = false,
                });
            }
            catch (Exception ex)
            {
                return MakeResult(id, new JsonObject
                {
                    ["content"] = new JsonArray(
                        new JsonObject
                        {
                            ["type"] = "text",
                            ["text"] = $"Error: {ex.Message}",
                        }),
                    ["isError"] = true,
                });
            }
        }

        private static string ExecDoctor()
        {
            var report = EnvironmentDoctor.Inspect(_workspaceRoot);
            return JsonSerializer.Serialize(report, GameIrJsonContext.Default.DoctorReport);
        }

        private static string ExecValidate(JsonObject args)
        {
            var irPath = ResolveSandboxedPath(RequireString(args, "ir_path"));
            var doc = LoadIr(irPath);
            var res = GameIrValidator.Validate(doc);

            var payload = new JsonObject
            {
                ["valid"] = res.IsValid,
                ["project_id"] = doc.Project.Id,
                ["scenes"] = doc.Scenes.Count,
                ["characters"] = doc.Characters.Count,
                ["pending_count"] = res.PendingTasks.Count,
                ["errors"] = ToJsonArray(res.Errors),
                ["warnings"] = ToJsonArray(res.Warnings),
            };
            return payload.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }

        private static string ExecPendingTasks(JsonObject args)
        {
            var irPath = ResolveSandboxedPath(RequireString(args, "ir_path"));
            var roleFilter = args["target_role"]?.GetValue<string>();
            var doc = LoadIr(irPath);
            var res = GameIrValidator.Validate(doc);

            var tasks = string.IsNullOrWhiteSpace(roleFilter)
                ? res.PendingTasks
                : res.PendingTasks.FindAll(t => string.Equals(t.TargetRole, roleFilter, StringComparison.OrdinalIgnoreCase));

            var board = new PendingTaskBoard
            {
                ProjectId = doc.Project.Id,
                ProjectTitle = doc.Project.Title,
                TotalPending = tasks.Count,
                Tasks = tasks,
            };
            return JsonSerializer.Serialize(board, GameIrJsonContext.Default.PendingTaskBoard);
        }

        private static string ExecGenerate(JsonObject args)
        {
            var irPath = ResolveSandboxedPath(RequireString(args, "ir_path"));
            var profileArg = args["profile"]?.GetValue<string>();
            var roleFilter = args["target_role"]?.GetValue<string>();

            ExecutionProfile? profile = null;
            int maxParallel = 1;
            if (!string.IsNullOrWhiteSpace(profileArg))
            {
                profile = ProfileLoader.Load(profileArg, _workspaceRoot);
                maxParallel = profile.MaxParallel;
            }
            if (args["max_parallel"] != null)
                maxParallel = Math.Max(1, args["max_parallel"]!.GetValue<int>());

            var builtin = new BuiltinProceduralGenerator();
            var map = new Dictionary<string, IAssetGenerator>();
            AddGen(map, "art-worker", args["cmd_art"]?.GetValue<string>(), args["url_art"]?.GetValue<string>(), profile?.Providers.GetValueOrDefault("image"), ".png", builtin);
            AddGen(map, "voice-worker", args["cmd_voice"]?.GetValue<string>(), args["url_voice"]?.GetValue<string>(), profile?.Providers.GetValueOrDefault("tts"), ".wav", builtin);
            AddGen(map, "music-worker", args["cmd_music"]?.GetValue<string>(), args["url_music"]?.GetValue<string>(), profile?.Providers.GetValueOrDefault("music"), ".wav", builtin);

            var pipeline = new GenerationPipeline(map);
            var summary = pipeline.RunAsync(irPath, roleFilter, maxParallel).GetAwaiter().GetResult();

            return new JsonObject
            {
                ["profile"] = profile?.Name ?? "builtin-default",
                ["total_found"] = summary.TotalFound,
                ["generated"] = summary.Generated,
                ["failed"] = summary.Failed,
                ["errors"] = ToJsonArray(summary.Errors),
            }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }

        private static void AddGen(
            Dictionary<string, IAssetGenerator> map,
            string role,
            string? cliCmd,
            string? httpUrl,
            ProviderBinding? binding,
            string ext,
            IAssetGenerator fallback)
        {
            if (!string.IsNullOrWhiteSpace(cliCmd)) { map[role] = new CliOneshotGenerator(cliCmd, ext); return; }
            if (!string.IsNullOrWhiteSpace(httpUrl)) { map[role] = new HttpEndpointGenerator(httpUrl, ext); return; }
            if (binding != null)
            {
                if (binding.Adapter is "agent-tool" or "none" or "placeholder") return;
                if (binding.Adapter == "cli-oneshot" && !string.IsNullOrWhiteSpace(binding.Command))
                {
                    map[role] = new CliOneshotGenerator(binding.Command, ext);
                    return;
                }
                if (!string.IsNullOrWhiteSpace(binding.BaseUrl))
                {
                    var token = string.IsNullOrWhiteSpace(binding.ApiKeyEnv) ? null : Environment.GetEnvironmentVariable(binding.ApiKeyEnv);
                    map[role] = new HttpEndpointGenerator(binding.BaseUrl, ext, token);
                    return;
                }
            }
            map[role] = fallback;
        }

        private static string ExecRegisterAsset(JsonObject args)
        {
            var irPath = ResolveSandboxedPath(RequireString(args, "ir_path"));
            var assetRef = RequireString(args, "asset_ref");
            var relPath = RequireString(args, "asset_path");
            var hash = args["content_hash"]?.GetValue<string>();

            // Guard against path traversal in relative asset path
            if (Path.IsPathRooted(relPath) || relPath.Contains("..", StringComparison.Ordinal))
                throw new ArgumentException("asset_path must be a safe relative path within the project.");

            AssetRegistrar.Register(irPath, assetRef, relPath, hash);
            return new JsonObject
            {
                ["status"] = "registered",
                ["asset_ref"] = assetRef,
                ["asset_path"] = relPath,
            }.ToJsonString();
        }

        private static string ExecExportHtml5(JsonObject args)
        {
            var irPath = ResolveSandboxedPath(RequireString(args, "ir_path"));
            var outDir = ResolveSandboxedPath(RequireString(args, "out_dir"));
            var webRuntime = args["web_runtime_dir"]?.GetValue<string>();
            var runtimeDir = string.IsNullOrWhiteSpace(webRuntime)
                ? Path.Combine(_workspaceRoot, "web-runtime")
                : ResolveSandboxedPath(webRuntime);

            var doc = LoadIr(irPath);
            var res = GameIrValidator.Validate(doc);
            if (!res.IsValid)
                throw new InvalidOperationException("Validation failed: " + string.Join("; ", res.Errors));

            BundleExporters.ExportHtml5(irPath, runtimeDir, outDir);
            return new JsonObject
            {
                ["status"] = "exported",
                ["target"] = "html5",
                ["out_dir"] = outDir,
            }.ToJsonString();
        }

        private static string ExecExportUnity(JsonObject args)
        {
            var irPath = ResolveSandboxedPath(RequireString(args, "ir_path"));
            var outDir = ResolveSandboxedPath(RequireString(args, "out_dir"));

            var doc = LoadIr(irPath);
            var res = GameIrValidator.Validate(doc);
            if (!res.IsValid)
                throw new InvalidOperationException("Validation failed: " + string.Join("; ", res.Errors));

            var manifest = BundleExporters.ExportUnity(doc, irPath, outDir);
            return JsonSerializer.Serialize(manifest, GameIrJsonContext.Default.UnityBundleManifest);
        }

        private static string ExecDeployItch(JsonObject args)
        {
            var distDir = ResolveSandboxedPath(RequireString(args, "dist_dir"));
            var target = RequireString(args, "itch_target");
            bool dryRun = args["dry_run"]?.GetValue<bool>() ?? true;

            var res = ItchDeployer.PushAsync(distDir, target, dryRun).GetAwaiter().GetResult();
            if (!res.Success)
                throw new InvalidOperationException(res.Error ?? "butler push failed.");

            return new JsonObject
            {
                ["status"] = res.DryRun ? "dry-run" : "deployed",
                ["command"] = res.CommandPreview,
                ["output"] = res.Output,
            }.ToJsonString();
        }

        private static string ResolveSandboxedPath(string inputPath)
        {
            var combined = Path.IsPathRooted(inputPath)
                ? Path.GetFullPath(inputPath)
                : Path.GetFullPath(Path.Combine(_workspaceRoot, inputPath));

            var rootWithSep = _workspaceRoot.EndsWith(Path.DirectorySeparatorChar)
                ? _workspaceRoot
                : _workspaceRoot + Path.DirectorySeparatorChar;

            if (!string.Equals(combined, _workspaceRoot, StringComparison.OrdinalIgnoreCase) &&
                !combined.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException($"Path escapes workspace root: {inputPath}");
            }

            return combined;
        }

        private static string RequireString(JsonObject obj, string key)
        {
            var val = obj[key]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(val))
                throw new ArgumentException($"Missing required argument '{key}'.");
            return val;
        }

        private static GameIrDocument LoadIr(string irPath)
        {
            var json = File.ReadAllText(irPath, Encoding.UTF8);
            return JsonSerializer.Deserialize(json, GameIrJsonContext.Default.GameIrDocument)
                ?? throw new InvalidDataException("Invalid Game IR JSON.");
        }

        private static JsonArray ToJsonArray(List<string> items)
        {
            var arr = new JsonArray();
            foreach (var item in items) arr.Add(JsonValue.Create(item));
            return arr;
        }

        private static JsonObject MakeResult(JsonNode? id, JsonNode result) => new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result,
        };

        private static JsonObject MakeError(JsonNode? id, int code, string message) => new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message,
            },
        };

        private static JsonArray BuildToolSchemas() => new JsonArray(
            ToolDef("kuroko_doctor", "Inspect VM/host RAM, CPU, swap, and tmpfs to recommend the safest execution profile.", new JsonObject()),
            ToolDef("kuroko_validate", "Validate a Game IR JSON file and report errors, warnings, and pending asset count.",
                new JsonObject { ["ir_path"] = Prop("string", "Relative path to game.ir.json") }, "ir_path"),
            ToolDef("kuroko_pending_tasks", "Return ungenerated asset tasks (art-worker, voice-worker, music-worker) for solo, overnight batch, or multi-agent board pickup.",
                new JsonObject
                {
                    ["ir_path"] = Prop("string", "Relative path to game.ir.json"),
                    ["profile"] = Prop("string", "Optional profile name or path (e.g. vm-micro, vm-compact, vm-standard-cpu, gpu-full)"),
                    ["target_role"] = Prop("string", "Optional filter: art-worker, voice-worker, or music-worker"),
                }, "ir_path"),
            ToolDef("kuroko_generate", "Generate missing images, voices, and BGM (uses built-in procedural SVG/WAV by default, or any configured CLI/HTTP BYOM provider such as Irodori-CPU, Anima-CPU, ComfyUI, ACE).",
                new JsonObject
                {
                    ["ir_path"] = Prop("string", "Relative path to game.ir.json"),
                    ["profile"] = Prop("string", "Optional profile name or path (e.g. vm-micro, vm-compact, vm-standard-cpu, gpu-full)"),
                    ["target_role"] = Prop("string", "Optional filter: art-worker, voice-worker, or music-worker"),
                    ["max_parallel"] = Prop("integer", "Concurrency limit (use 1 for --sequential low-RAM VMs)"),
                    ["cmd_art"] = Prop("string", "Optional CLI template for art-worker (e.g. anima-cpu --prompt {prompt} --out {out})"),
                    ["cmd_voice"] = Prop("string", "Optional CLI template for voice-worker (e.g. irodori-cpu --text {prompt} --out {out})"),
                    ["cmd_music"] = Prop("string", "Optional CLI template for music-worker"),
                    ["url_art"] = Prop("string", "Optional HTTP POST endpoint for art-worker"),
                    ["url_voice"] = Prop("string", "Optional HTTP POST endpoint for voice-worker"),
                    ["url_music"] = Prop("string", "Optional HTTP POST endpoint for music-worker"),
                }, "ir_path"),
            ToolDef("kuroko_register_asset", "Attach an asset generated by host AI tools (e.g., Muse image gen, Irodori-CPU, Anima-CPU) into game.ir.json.",
                new JsonObject
                {
                    ["ir_path"] = Prop("string", "Relative path to game.ir.json"),
                    ["asset_ref"] = Prop("string", "Target asset_ref from kuroko_pending_tasks (e.g. assets.backgrounds.atelier_night)"),
                    ["asset_path"] = Prop("string", "Relative path to the generated file (e.g. assets/images/bg_atelier.png)"),
                    ["content_hash"] = Prop("string", "Optional content_hash from kuroko_pending_tasks"),
                }, "ir_path", "asset_ref", "asset_path"),
            ToolDef("kuroko_export_html5", "Export a standalone static HTML5/itch.io playable bundle.",
                new JsonObject
                {
                    ["ir_path"] = Prop("string", "Relative path to game.ir.json"),
                    ["out_dir"] = Prop("string", "Output directory (e.g. dist/html5)"),
                    ["web_runtime_dir"] = Prop("string", "Optional custom web-runtime directory"),
                }, "ir_path", "out_dir"),
            ToolDef("kuroko_export_unity", "Export a Unity UPM-compatible game.ir.json + kuroko-bundle.json package.",
                new JsonObject
                {
                    ["ir_path"] = Prop("string", "Relative path to game.ir.json"),
                    ["out_dir"] = Prop("string", "Output directory (e.g. dist/unity)"),
                }, "ir_path", "out_dir"),
            ToolDef("kuroko_deploy_itch", "Deploy an exported HTML5 or desktop build to itch.io via butler CLI (defaults to dry_run=true for safety).",
                new JsonObject
                {
                    ["dist_dir"] = Prop("string", "Directory to push (e.g. dist/html5)"),
                    ["itch_target"] = Prop("string", "itch.io target in 'user/game:channel' format"),
                    ["dry_run"] = Prop("boolean", "Preview command without uploading (default: true)"),
                }, "dist_dir", "itch_target"));

        private static JsonObject ToolDef(string name, string description, JsonObject properties, params string[] required)
        {
            var reqArr = new JsonArray();
            foreach (var r in required) reqArr.Add(JsonValue.Create(r));

            return new JsonObject
            {
                ["name"] = name,
                ["description"] = description,
                ["inputSchema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = properties,
                    ["required"] = reqArr,
                },
            };
        }

        private static JsonObject Prop(string type, string description) => new JsonObject
        {
            ["type"] = type,
            ["description"] = description,
        };
    }
}
