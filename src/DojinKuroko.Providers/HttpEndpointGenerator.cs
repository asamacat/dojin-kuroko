using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace DojinKuroko.Providers
{
    /// <summary>
    /// Generic HTTP POST adapter for local/cloud AI servers (Irodori-TTS HTTP, ACE HTTP, ComfyUI/Forge wrappers).
    /// Posts JSON { task_id, kind, prompt, content_hash } and writes the binary response directly to disk.
    /// </summary>
    public sealed class HttpEndpointGenerator : IAssetGenerator
    {
        private static readonly HttpClient SharedHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        private readonly string _endpointUrl;
        private readonly string _extension;
        private readonly string? _bearerToken;

        public string Name => "http-post";

        public HttpEndpointGenerator(string endpointUrl, string extension, string? bearerToken = null)
        {
            _endpointUrl = endpointUrl;
            _extension = extension.StartsWith('.') ? extension : "." + extension;
            _bearerToken = bearerToken;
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

            var body = new JsonObject
            {
                ["task_id"] = task.TaskId,
                ["kind"] = task.Kind,
                ["prompt"] = task.Prompt ?? "",
                ["content_hash"] = task.ContentHash,
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, _endpointUrl)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            if (!string.IsNullOrWhiteSpace(_bearerToken))
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _bearerToken);

            using var res = await SharedHttp.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
            {
                var errBody = await res.Content.ReadAsStringAsync(ct);
                return new GenerationResult { Success = false, ErrorMessage = $"HTTP {(int)res.StatusCode}: {errBody}" };
            }

            var bytes = await res.Content.ReadAsByteArrayAsync(ct);
            await File.WriteAllBytesAsync(outPath, bytes, ct);

            var relSub = subFolder.Replace('\\', '/');
            return new GenerationResult
            {
                Success = true,
                RelativePath = $"{request.RelativeAssetPrefix}/{relSub}/{fileName}",
            };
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
