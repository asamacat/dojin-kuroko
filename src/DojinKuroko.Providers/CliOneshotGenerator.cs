using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DojinKuroko.Providers
{
    /// <summary>
    /// Runs any local CPU/GPU CLI tool (e.g., irodori-cpu, anima-cpu, sd, piper, fluidsynth)
    /// as a one-shot process so memory is completely released after every asset.
    /// Template example: "irodori-cpu --text {prompt} --out {out}"
    /// </summary>
    public sealed class CliOneshotGenerator : IAssetGenerator
    {
        private readonly string _commandTemplate;
        private readonly string _extension;

        public string Name => "cli-oneshot";

        public CliOneshotGenerator(string commandTemplate, string extension)
        {
            _commandTemplate = commandTemplate;
            _extension = extension.StartsWith('.') ? extension : "." + extension;
        }

        public async Task<GenerationResult> GenerateAsync(GenerationRequest request, CancellationToken ct = default)
        {
            var task = request.Task;
            var subFolder = task.Kind switch
            {
                "bgm" => Path.Combine("audio", "bgm"),
                "voice" => Path.Combine("audio", "voices"),
                "se" => Path.Combine("audio", "se"),
                _ => "images",
            };

            var outFolder = Path.Combine(request.OutputDirectory, subFolder);
            Directory.CreateDirectory(outFolder);

            var fileName = $"{Sanitize(task.TaskId)}{_extension}";
            var outPath = Path.Combine(outFolder, fileName);

            var tokens = SplitArguments(_commandTemplate);
            if (tokens.Count == 0)
                return new GenerationResult { Success = false, ErrorMessage = "Empty CLI command template." };

            var psi = new ProcessStartInfo
            {
                FileName = tokens[0],
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            for (int i = 1; i < tokens.Count; i++)
            {
                var arg = tokens[i]
                    .Replace("{prompt}", task.Prompt ?? "", StringComparison.Ordinal)
                    .Replace("{text}", task.Prompt ?? "", StringComparison.Ordinal)
                    .Replace("{out}", outPath, StringComparison.Ordinal)
                    .Replace("{id}", task.TaskId, StringComparison.Ordinal)
                    .Replace("{hash}", task.ContentHash, StringComparison.Ordinal);
                psi.ArgumentList.Add(arg);
            }

            using var proc = Process.Start(psi);
            if (proc == null)
                return new GenerationResult { Success = false, ErrorMessage = $"Failed to start '{tokens[0]}'." };

            var stderrTask = proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            var stderr = await stderrTask;

            if (proc.ExitCode != 0)
                return new GenerationResult { Success = false, ErrorMessage = $"{tokens[0]} exited with {proc.ExitCode}: {stderr.Trim()}" };

            if (!File.Exists(outPath))
                return new GenerationResult { Success = false, ErrorMessage = $"Command succeeded but expected file was not created: {outPath}" };

            var relSub = subFolder.Replace('\\', '/');
            return new GenerationResult
            {
                Success = true,
                RelativePath = $"{request.RelativeAssetPrefix}/{relSub}/{fileName}",
            };
        }

        private static List<string> SplitArguments(string commandLine)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;

            foreach (var c in commandLine)
            {
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                }
                else if (char.IsWhiteSpace(c) && !inQuotes)
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }
                }
                else
                {
                    current.Append(c);
                }
            }

            if (current.Length > 0) result.Add(current.ToString());
            return result;
        }

        private static string Sanitize(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            foreach (var ch in raw)
                sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
            return sb.ToString();
        }
    }
}
