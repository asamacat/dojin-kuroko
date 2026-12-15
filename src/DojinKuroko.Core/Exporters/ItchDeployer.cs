using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DojinKuroko.Core.Exporters
{
    public sealed class ItchDeployResult
    {
        public bool Success { get; set; }
        public bool DryRun { get; set; }
        public string CommandPreview { get; set; } = "";
        public string Output { get; set; } = "";
        public string? Error { get; set; }
    }

    /// <summary>
    /// Wraps itch.io's official `butler` CLI for differential HTML5/desktop deployment.
    /// Target format: "username/game-slug:channel" (e.g. "asamacat/hello-kuroko:html5").
    /// </summary>
    public static class ItchDeployer
    {
        private static readonly Regex TargetPattern = new Regex(
            @"^[a-zA-Z0-9_-]+/[a-zA-Z0-9_-]+:[a-zA-Z0-9_-]+$",
            RegexOptions.Compiled);

        public static async Task<ItchDeployResult> PushAsync(
            string distDir,
            string itchTarget,
            bool dryRun = false,
            string butlerBinary = "butler",
            CancellationToken ct = default)
        {
            if (!Directory.Exists(distDir))
                return new ItchDeployResult { Success = false, Error = $"Distribution directory not found: {distDir}" };

            if (!TargetPattern.IsMatch(itchTarget))
                return new ItchDeployResult { Success = false, Error = $"Invalid itch target '{itchTarget}'. Expected 'user/game:channel'." };

            var fullDir = Path.GetFullPath(distDir);
            var preview = $"{butlerBinary} push \"{fullDir}\" {itchTarget}";

            if (dryRun)
            {
                return new ItchDeployResult
                {
                    Success = true,
                    DryRun = true,
                    CommandPreview = preview,
                    Output = $"[dry-run] Would execute: {preview}",
                };
            }

            var psi = new ProcessStartInfo
            {
                FileName = butlerBinary,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("push");
            psi.ArgumentList.Add(fullDir);
            psi.ArgumentList.Add(itchTarget);

            using var proc = Process.Start(psi);
            if (proc == null)
                return new ItchDeployResult { Success = false, CommandPreview = preview, Error = $"Failed to start '{butlerBinary}'. Is itch.io butler installed?" };

            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();
            await Task.Run(() => proc.WaitForExit(), ct);

            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            return new ItchDeployResult
            {
                Success = proc.ExitCode == 0,
                DryRun = false,
                CommandPreview = preview,
                Output = stdout.Trim(),
                Error = proc.ExitCode == 0 ? null : stderr.Trim(),
            };
        }
    }
}
