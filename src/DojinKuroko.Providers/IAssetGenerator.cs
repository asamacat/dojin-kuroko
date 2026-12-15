using System.Threading;
using System.Threading.Tasks;
using DojinKuroko.Core.Models;

namespace DojinKuroko.Providers
{
    public sealed class GenerationRequest
    {
        public PendingTask Task { get; init; } = new PendingTask();
        public string OutputDirectory { get; init; } = "";
        public string RelativeAssetPrefix { get; init; } = "assets";
    }

    public sealed class GenerationResult
    {
        public bool Success { get; init; }
        public string RelativePath { get; init; } = "";
        public string? ErrorMessage { get; init; }
    }

    public interface IAssetGenerator
    {
        string Name { get; }
        Task<GenerationResult> GenerateAsync(GenerationRequest request, CancellationToken ct = default);
    }
}
