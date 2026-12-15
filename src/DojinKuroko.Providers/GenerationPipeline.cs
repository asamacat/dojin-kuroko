using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DojinKuroko.Core.Assets;
using DojinKuroko.Core.Models;
using DojinKuroko.Core.Validation;

namespace DojinKuroko.Providers
{
    public sealed class GenerationSummary
    {
        public int TotalFound { get; set; }
        public int Generated { get; set; }
        public int Failed { get; set; }
        public List<string> Errors { get; } = new List<string>();
    }

    public sealed class GenerationPipeline
    {
        private readonly Dictionary<string, IAssetGenerator> _roleGenerators;

        public GenerationPipeline(Dictionary<string, IAssetGenerator> roleGenerators)
        {
            _roleGenerators = roleGenerators;
        }

        public async Task<GenerationSummary> RunAsync(
            string irPath,
            string? roleFilter = null,
            int maxParallel = 1,
            Action<string>? log = null,
            CancellationToken ct = default)
        {
            var json = await File.ReadAllTextAsync(irPath, Encoding.UTF8, ct);
            var doc = JsonSerializer.Deserialize(json, GameIrJsonContext.Default.GameIrDocument)
                ?? throw new InvalidDataException("Invalid Game IR JSON.");

            var validation = GameIrValidator.Validate(doc);
            if (!validation.IsValid)
                throw new InvalidOperationException("Game IR validation failed: " + string.Join("; ", validation.Errors));

            var tasks = string.IsNullOrWhiteSpace(roleFilter)
                ? validation.PendingTasks
                : validation.PendingTasks.FindAll(t => string.Equals(t.TargetRole, roleFilter, StringComparison.OrdinalIgnoreCase));

            var summary = new GenerationSummary { TotalFound = tasks.Count };
            if (tasks.Count == 0) return summary;

            var irDir = Path.GetDirectoryName(Path.GetFullPath(irPath)) ?? Directory.GetCurrentDirectory();
            var assetsDir = Path.Combine(irDir, "assets");
            Directory.CreateDirectory(assetsDir);

            var gate = new SemaphoreSlim(Math.Max(1, maxParallel));
            var registerLock = new object();
            var workers = new List<Task>();

            foreach (var task in tasks)
            {
                if (!_roleGenerators.TryGetValue(task.TargetRole, out var generator))
                {
                    log?.Invoke($"[skip] {task.TaskId} (no generator configured for role '{task.TargetRole}')");
                    continue;
                }

                await gate.WaitAsync(ct);
                workers.Add(Task.Run(async () =>
                {
                    try
                    {
                        log?.Invoke($"[gen:{generator.Name}] {task.TaskId} ({task.AssetRef})");
                        var res = await generator.GenerateAsync(new GenerationRequest
                        {
                            Task = task,
                            OutputDirectory = assetsDir,
                            RelativeAssetPrefix = "assets",
                        }, ct);

                        if (res.Success)
                        {
                            lock (registerLock)
                            {
                                AssetRegistrar.Register(irPath, task.AssetRef, res.RelativePath, task.ContentHash);
                                summary.Generated++;
                            }
                            log?.Invoke($"[ok]   {task.TaskId} -> {res.RelativePath}");
                        }
                        else
                        {
                            lock (registerLock)
                            {
                                summary.Failed++;
                                summary.Errors.Add($"{task.TaskId}: {res.ErrorMessage}");
                            }
                            log?.Invoke($"[fail] {task.TaskId}: {res.ErrorMessage}");
                        }
                    }
                    finally
                    {
                        gate.Release();
                    }
                }, ct));
            }

            await Task.WhenAll(workers);
            return summary;
        }
    }
}
