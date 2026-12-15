using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using DojinKuroko.Core.Diagnostics;
using DojinKuroko.Core.Exporters;
using DojinKuroko.Core.Models;
using DojinKuroko.Core.Profiles;
using DojinKuroko.Core.Validation;
using DojinKuroko.Providers;

namespace DojinKuroko.Cli
{
    internal static class Program
    {
        private const string Version = "0.1.0";

        public static int Main(string[] args)
        {
            if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
            {
                PrintHelp();
                return 0;
            }

            if (args[0] is "-v" or "--version")
            {
                Console.WriteLine($"kuroko {Version}");
                return 0;
            }

            try
            {
                return args[0] switch
                {
                    "doctor" => RunDoctor(args),
                    "validate" => RunValidate(args),
                    "generate" => RunGenerateAsync(args).GetAwaiter().GetResult(),
                    "export" => RunExport(args),
                    "deploy" => RunDeployAsync(args).GetAwaiter().GetResult(),
                    _ => UnknownCommand(args[0]),
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[error] {ex.Message}");
                return 1;
            }
        }

        private static int RunDoctor(string[] args)
        {
            bool asJson = Array.Exists(args, a => a == "--json");
            var report = EnvironmentDoctor.Inspect(Directory.GetCurrentDirectory());

            if (asJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(report, GameIrJsonContext.Default.DoctorReport));
                return 0;
            }

            Console.WriteLine("=== Dojin-Kuroko Environment Doctor ===");
            Console.WriteLine($"OS                 : {report.Os}");
            Console.WriteLine($"CPU Cores          : {report.CpuCores}");
            Console.WriteLine($"RAM (Avail / Total): {report.AvailableRamMb} MiB / {report.TotalRamMb} MiB");
            Console.WriteLine($"Swap Total         : {report.SwapTotalMb} MiB");
            Console.WriteLine($"WorkDir Free Disk  : {report.WorkDirFreeMb} MiB (tmpfs: {report.WorkDirIsTmpfs})");
            Console.WriteLine($"Recommended Profile: {report.RecommendedProfile} (profiles/{report.RecommendedProfile}.yaml)");

            if (report.Warnings.Count > 0)
            {
                Console.WriteLine("\nWarnings:");
                foreach (var w in report.Warnings)
                    Console.WriteLine($"  - {w}");
            }

            return 0;
        }

        private static int RunValidate(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: kuroko validate <path/to/game.ir.json> [--pending-json]");
                return 1;
            }

            var path = args[1];
            bool pendingJson = Array.Exists(args, a => a == "--pending-json");
            var doc = LoadIr(path);
            var res = GameIrValidator.Validate(doc);

            if (pendingJson)
            {
                var board = new PendingTaskBoard
                {
                    ProjectId = doc.Project.Id,
                    ProjectTitle = doc.Project.Title,
                    TotalPending = res.PendingTasks.Count,
                    Tasks = res.PendingTasks,
                };
                Console.WriteLine(JsonSerializer.Serialize(board, GameIrJsonContext.Default.PendingTaskBoard));
                return res.IsValid ? 0 : 1;
            }

            Console.WriteLine($"Project : {doc.Project.Title} ({doc.Project.Id})");
            Console.WriteLine($"Scenes  : {doc.Scenes.Count}, Characters: {doc.Characters.Count}");
            Console.WriteLine($"Pending : {res.PendingAssets.Count} ungenerated asset(s)");

            foreach (var p in res.PendingAssets)
                Console.WriteLine($"  [pending] {p}");

            foreach (var w in res.Warnings)
                Console.WriteLine($"  [warn]    {w}");

            foreach (var e in res.Errors)
                Console.Error.WriteLine($"  [error]   {e}");

            if (res.IsValid)
            {
                Console.WriteLine("Validation PASSED.");
                return 0;
            }

            Console.Error.WriteLine($"Validation FAILED with {res.Errors.Count} error(s).");
            return 1;
        }

        private static async Task<int> RunGenerateAsync(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: kuroko generate <path/to/game.ir.json> [--profile <name|path>] [--role <role>] [--parallel N] [--cmd-art <tpl>] [--cmd-voice <tpl>] [--cmd-music <tpl>] [--url-art <url>] [--url-voice <url>] [--url-music <url>]");
                return 1;
            }

            var irPath = args[1];
            var profileArg = GetOption(args, "--profile");
            var roleFilter = GetOption(args, "--role");
            int maxParallel = 1;

            ExecutionProfile? profile = null;
            if (!string.IsNullOrWhiteSpace(profileArg))
            {
                profile = ProfileLoader.Load(profileArg, Directory.GetCurrentDirectory());
                maxParallel = profile.MaxParallel;
                Console.WriteLine($"Loaded profile '{profile.Name}' (mode: {profile.Mode}, max_parallel: {profile.MaxParallel}, budget: {profile.MemoryBudgetMb} MiB)");
            }

            if (int.TryParse(GetOption(args, "--parallel"), out var p) && p > 0)
                maxParallel = p;

            var builtin = new BuiltinProceduralGenerator();
            var map = new Dictionary<string, IAssetGenerator>();
            AddRoleGenerator(map, "art-worker", GetOption(args, "--cmd-art"), GetOption(args, "--url-art"), profile?.Providers.GetValueOrDefault("image"), ".png", builtin);
            AddRoleGenerator(map, "voice-worker", GetOption(args, "--cmd-voice"), GetOption(args, "--url-voice"), profile?.Providers.GetValueOrDefault("tts"), ".wav", builtin);
            AddRoleGenerator(map, "music-worker", GetOption(args, "--cmd-music"), GetOption(args, "--url-music"), profile?.Providers.GetValueOrDefault("music"), ".wav", builtin);

            var pipeline = new GenerationPipeline(map);
            var summary = await pipeline.RunAsync(irPath, roleFilter, maxParallel, Console.WriteLine);

            Console.WriteLine($"Generation finished: {summary.Generated}/{summary.TotalFound} succeeded, {summary.Failed} failed.");
            return summary.Failed == 0 ? 0 : 1;
        }

        private static void AddRoleGenerator(
            Dictionary<string, IAssetGenerator> map,
            string role,
            string? cliCmd,
            string? httpUrl,
            ProviderBinding? binding,
            string ext,
            IAssetGenerator fallback)
        {
            if (!string.IsNullOrWhiteSpace(cliCmd))
            {
                map[role] = new CliOneshotGenerator(cliCmd, ext);
                return;
            }
            if (!string.IsNullOrWhiteSpace(httpUrl))
            {
                map[role] = new HttpEndpointGenerator(httpUrl, ext);
                return;
            }
            if (binding != null)
            {
                if (binding.Adapter is "agent-tool" or "none" or "placeholder")
                    return; // Intentionally delegated to host AI or skipped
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

        private static int RunExport(string[] args)
        {
            if (args.Length < 3)
            {
                Console.Error.WriteLine("Usage: kuroko export <html5|unity> <path/to/game.ir.json> --out <dir> [--web-runtime <dir>]");
                return 1;
            }

            var target = args[1].ToLowerInvariant();
            var irPath = args[2];
            var outDir = GetOption(args, "--out") ?? Path.Combine("dist", target);

            var doc = LoadIr(irPath);
            var validation = GameIrValidator.Validate(doc);
            if (!validation.IsValid)
            {
                foreach (var e in validation.Errors)
                    Console.Error.WriteLine($"  [error] {e}");
                return 1;
            }

            switch (target)
            {
                case "html5":
                {
                    var webRuntime = GetOption(args, "--web-runtime") ?? FindWebRuntimeDir();
                    BundleExporters.ExportHtml5(irPath, webRuntime, outDir);
                    Console.WriteLine($"Exported HTML5 bundle -> {Path.GetFullPath(outDir)}");
                    return 0;
                }
                case "unity":
                {
                    var manifest = BundleExporters.ExportUnity(doc, irPath, outDir);
                    Console.WriteLine($"Exported Unity UPM bundle -> {Path.GetFullPath(outDir)} (sha256: {manifest.IrSha256[..12]}...)");
                    return 0;
                }
                default:
                    Console.Error.WriteLine($"Unknown export target '{target}'. Supported in v0.1: html5, unity.");
                    return 1;
            }
        }

        private static async Task<int> RunDeployAsync(string[] args)
        {
            if (args.Length < 3 || !string.Equals(args[1], "itch", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("Usage: kuroko deploy itch <dist-dir> --target <user/game:channel> [--dry-run]");
                return 1;
            }

            var distDir = args[2];
            var target = GetOption(args, "--target") ?? "";
            bool dryRun = Array.Exists(args, a => a == "--dry-run");
            var butlerBin = GetOption(args, "--butler") ?? "butler";

            var res = await ItchDeployer.PushAsync(distDir, target, dryRun, butlerBin);
            if (res.Success)
            {
                Console.WriteLine(res.Output);
                return 0;
            }

            Console.Error.WriteLine($"[deploy error] {res.Error}");
            return 1;
        }

        private static GameIrDocument LoadIr(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException($"Game IR file not found: {path}");

            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize(json, GameIrJsonContext.Default.GameIrDocument)
                ?? throw new InvalidDataException("Failed to deserialize Game IR JSON.");
        }

        private static string? GetOption(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name) return args[i + 1];
            }
            return null;
        }

        private static string FindWebRuntimeDir()
        {
            var candidates = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "web-runtime"),
                Path.Combine(AppContext.BaseDirectory, "web-runtime"),
            };

            foreach (var c in candidates)
            {
                if (Directory.Exists(c)) return c;
            }

            return Path.Combine(Directory.GetCurrentDirectory(), "web-runtime");
        }

        private static int UnknownCommand(string cmd)
        {
            Console.Error.WriteLine($"Unknown command '{cmd}'. Run 'kuroko --help' for usage.");
            return 1;
        }

        private static void PrintHelp()
        {
            Console.WriteLine(
                """
                dojin-kuroko (kuroko) — Lightweight BYOM AI Doujin/Indie Game Orchestrator

                Usage:
                  kuroko doctor [--json]
                  kuroko validate <path/to/game.ir.json> [--pending-json]
                  kuroko generate <path/to/game.ir.json> [--role <role>] [--parallel N] [--cmd-art <tpl>] [--cmd-voice <tpl>] [--cmd-music <tpl>] [--url-art <url>] [--url-voice <url>] [--url-music <url>]
                  kuroko export html5 <path/to/game.ir.json> --out <dir> [--web-runtime <dir>]
                  kuroko export unity <path/to/game.ir.json> --out <dir>
                  kuroko deploy itch <dist-dir> --target <user/game:channel> [--dry-run]
                """);
        }
    }
}
