using System;
using System.IO;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DojinKuroko.Providers
{
    /// <summary>
    /// Zero-dependency procedural asset generator (SVG artwork + PCM 16-bit WAV audio).
    /// Lets anyone immediately experience a playable, audiovisual HTML5/Unity game
    /// even with zero GPU and zero external AI models installed.
    /// </summary>
    public sealed class BuiltinProceduralGenerator : IAssetGenerator
    {
        public string Name => "builtin-procedural";

        public Task<GenerationResult> GenerateAsync(GenerationRequest request, CancellationToken ct = default)
        {
            var task = request.Task;
            var safeId = SanitizeFileName(task.TaskId);

            return task.Kind switch
            {
                "bg" or "cg" => Task.FromResult(GenerateBackdropSvg(request, safeId, task.Kind == "cg")),
                "sprite" => Task.FromResult(GenerateSpriteSvg(request, safeId)),
                "bgm" => Task.FromResult(GenerateBgmWav(request, safeId)),
                "voice" => Task.FromResult(GenerateVoiceSynthWav(request, safeId)),
                _ => Task.FromResult(new GenerationResult { Success = false, ErrorMessage = $"Unsupported kind: {task.Kind}" }),
            };
        }

        private static GenerationResult GenerateBackdropSvg(GenerationRequest req, string safeId, bool isCg)
        {
            var subDir = Path.Combine(req.OutputDirectory, "images");
            Directory.CreateDirectory(subDir);
            var fileName = $"{safeId}.svg";
            var fullPath = Path.Combine(subDir, fileName);

            int hue = Math.Abs(req.Task.ContentHash.GetHashCode()) % 360;
            int hue2 = (hue + 48) % 360;
            string label = SecurityElement.Escape(req.Task.AssetRef);
            string prompt = SecurityElement.Escape(Truncate(req.Task.Prompt ?? "", 84));

            var svg = $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1920 1080" width="1920" height="1080">
                  <defs>
                    <linearGradient id="sky" x1="0%" y1="0%" x2="100%" y2="100%">
                      <stop offset="0%" stop-color="hsl({hue}, 42%, 16%)" />
                      <stop offset="55%" stop-color="hsl({hue2}, 38%, 22%)" />
                      <stop offset="100%" stop-color="hsl({hue}, 48%, 10%)" />
                    </linearGradient>
                    <radialGradient id="glow" cx="50%" cy="35%" r="55%">
                      <stop offset="0%" stop-color="hsl({hue2}, 85%, 72%)" stop-opacity="0.32" />
                      <stop offset="100%" stop-color="hsl({hue}, 50%, 10%)" stop-opacity="0" />
                    </radialGradient>
                  </defs>
                  <rect width="1920" height="1080" fill="url(#sky)" />
                  <rect width="1920" height="1080" fill="url(#glow)" />
                  <circle cx="1520" cy="240" r="140" fill="hsl({hue2}, 70%, 75%)" fill-opacity="0.16" />
                  <path d="M0 780 Q480 690 960 760 T1920 720 L1920 1080 L0 1080 Z" fill="rgba(10,14,24,0.55)" />
                  <rect x="48" y="68" width="960" height="72" rx="12" fill="rgba(0,0,0,0.35)" />
                  <text x="72" y="102" fill="rgba(255,255,255,0.85)" font-family="sans-serif" font-size="22" font-weight="700">{(isCg ? "EVENT CG" : "BACKGROUND")}: {label}</text>
                  <text x="72" y="128" fill="rgba(255,255,255,0.58)" font-family="sans-serif" font-size="16">{prompt}</text>
                </svg>
                """;

            File.WriteAllText(fullPath, svg, Encoding.UTF8);
            return new GenerationResult { Success = true, RelativePath = $"{req.RelativeAssetPrefix}/images/{fileName}" };
        }

        private static GenerationResult GenerateSpriteSvg(GenerationRequest req, string safeId)
        {
            var subDir = Path.Combine(req.OutputDirectory, "images");
            Directory.CreateDirectory(subDir);
            var fileName = $"{safeId}.svg";
            var fullPath = Path.Combine(subDir, fileName);

            var parts = req.Task.AssetRef.Split('.');
            var charId = parts.Length >= 2 ? parts[1] : "char";
            var expr = parts.Length >= 4 ? parts[3] : "neutral";

            string mouthPath = expr switch
            {
                "happy" => "M215 268 Q256 306 297 268",
                "thinking" => "M232 276 Q256 270 280 278",
                "angry" => "M225 284 Q256 262 287 284",
                _ => "M228 274 Q256 286 284 274",
            };

            string blush = expr is "happy" or "blush"
                ? """<ellipse cx="196" cy="248" rx="20" ry="10" fill="#ff8fab" fill-opacity="0.45"/><ellipse cx="316" cy="248" rx="20" ry="10" fill="#ff8fab" fill-opacity="0.45"/>"""
                : "";

            var svg = $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 768" width="512" height="768">
                  <defs>
                    <linearGradient id="hoodie" x1="0%" y1="0%" x2="0%" y2="100%">
                      <stop offset="0%" stop-color="#2b3248" />
                      <stop offset="100%" stop-color="#171b28" />
                    </linearGradient>
                  </defs>
                  <!-- Hoodie & shoulders -->
                  <path d="M96 768 C102 520 148 418 256 418 C364 418 410 520 416 768 Z" fill="url(#hoodie)" stroke="#8cb4ff" stroke-width="4" />
                  <path d="M180 432 Q256 488 332 432" fill="none" stroke="#8cb4ff" stroke-width="4" stroke-opacity="0.65" />
                  <!-- Hair back -->
                  <ellipse cx="256" cy="228" rx="126" ry="142" fill="#1b2030" />
                  <!-- Face -->
                  <ellipse cx="256" cy="236" rx="96" ry="108" fill="#ffe7d6" />
                  <!-- Hair bangs -->
                  <path d="M152 214 Q188 128 256 122 Q324 128 360 214 Q326 172 288 188 Q256 154 224 188 Q186 172 152 214 Z" fill="#1b2030" />
                  <!-- Eyes -->
                  <ellipse cx="214" cy="228" rx="14" ry="18" fill="#2b3d75" />
                  <ellipse cx="298" cy="228" rx="14" ry="18" fill="#2b3d75" />
                  <circle cx="218" cy="222" r="5" fill="#ffffff" />
                  <circle cx="302" cy="222" r="5" fill="#ffffff" />
                  {blush}
                  <!-- Mouth -->
                  <path d="{mouthPath}" fill="none" stroke="#7a4040" stroke-width="5" stroke-linecap="round" />
                  <!-- Badge -->
                  <rect x="136" y="540" width="240" height="58" rx="29" fill="rgba(140,180,255,0.18)" stroke="#8cb4ff" stroke-width="2" />
                  <text x="256" y="576" text-anchor="middle" fill="#dce8ff" font-family="sans-serif" font-size="22" font-weight="700">{SecurityElement.Escape(charId)} · {SecurityElement.Escape(expr)}</text>
                </svg>
                """;

            File.WriteAllText(fullPath, svg, Encoding.UTF8);
            return new GenerationResult { Success = true, RelativePath = $"{req.RelativeAssetPrefix}/images/{fileName}" };
        }

        private static GenerationResult GenerateBgmWav(GenerationRequest req, string safeId)
        {
            var subDir = Path.Combine(req.OutputDirectory, "audio", "bgm");
            Directory.CreateDirectory(subDir);
            var fileName = $"{safeId}.wav";
            var fullPath = Path.Combine(subDir, fileName);

            // Generate a gentle 8-second chill ambient chord loop (22050 Hz, 16-bit mono PCM)
            const int sampleRate = 22050;
            const double durationSec = 8.0;
            int sampleCount = (int)(sampleRate * durationSec);
            var samples = new short[sampleCount];

            // Lo-fi progression: Fmaj7 -> Em7 -> Dm7 -> Cmaj7 (2 sec each)
            double[][] chords =
            {
                new[] { 174.61, 220.00, 261.63, 329.63 },
                new[] { 164.81, 196.00, 246.94, 293.66 },
                new[] { 146.83, 174.61, 220.00, 261.63 },
                new[] { 130.81, 164.81, 196.00, 246.94 },
            };

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                int chordIdx = (int)(t / 2.0) % chords.Length;
                double localT = t % 2.0;
                double env = Math.Min(1.0, localT / 0.12) * Math.Exp(-localT * 0.45);
                double fadeEdges = Math.Min(1.0, t / 0.1) * Math.Min(1.0, (durationSec - t) / 0.1);

                double v = 0.0;
                foreach (var freq in chords[chordIdx])
                {
                    v += Math.Sin(2.0 * Math.PI * freq * t) * 0.14;
                }

                // Soft bell arpeggio
                double arpFreq = chords[chordIdx][(int)(t * 4.0) % 4] * 2.0;
                double arpLocal = (t * 4.0) % 1.0;
                v += Math.Sin(2.0 * Math.PI * arpFreq * t) * Math.Exp(-arpLocal * 6.0) * 0.10;

                double mixed = Math.Clamp(v * env * fadeEdges, -0.95, 0.95);
                samples[i] = (short)(mixed * short.MaxValue);
            }

            WriteWav16Mono(fullPath, sampleRate, samples);
            return new GenerationResult { Success = true, RelativePath = $"{req.RelativeAssetPrefix}/audio/bgm/{fileName}" };
        }

        private static GenerationResult GenerateVoiceSynthWav(GenerationRequest req, string safeId)
        {
            var subDir = Path.Combine(req.OutputDirectory, "audio", "voices");
            Directory.CreateDirectory(subDir);
            var fileName = $"{safeId}.wav";
            var fullPath = Path.Combine(subDir, fileName);

            // Retro VN-style soft vocal blip cadence matching dialogue length
            const int sampleRate = 22050;
            int textLen = Math.Clamp((req.Task.Prompt ?? "hello").Length, 4, 48);
            double syllableSec = 0.055;
            double durationSec = Math.Min(2.4, textLen * syllableSec);
            int sampleCount = (int)(sampleRate * durationSec);
            var samples = new short[sampleCount];

            int seed = Math.Abs(req.Task.ContentHash.GetHashCode());
            double basePitch = 360.0 + (seed % 110);

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / (double)sampleRate;
                int syl = (int)(t / syllableSec);
                double local = (t % syllableSec) / syllableSec;
                double pitch = basePitch + (((seed + syl * 37) % 7) * 22.0);
                double env = Math.Sin(Math.PI * local) * 0.22;
                double wave = Math.Sin(2.0 * Math.PI * pitch * t) * 0.75 + Math.Sin(4.0 * Math.PI * pitch * t) * 0.25;
                samples[i] = (short)(Math.Clamp(wave * env, -0.9, 0.9) * short.MaxValue);
            }

            WriteWav16Mono(fullPath, sampleRate, samples);
            return new GenerationResult { Success = true, RelativePath = $"{req.RelativeAssetPrefix}/audio/voices/{fileName}" };
        }

        private static void WriteWav16Mono(string path, int sampleRate, short[] samples)
        {
            using var fs = File.Create(path);
            using var bw = new BinaryWriter(fs);
            int byteRate = sampleRate * 2;
            int dataSize = samples.Length * 2;

            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataSize);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1); // PCM
            bw.Write((short)1); // Mono
            bw.Write(sampleRate);
            bw.Write(byteRate);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataSize);
            foreach (var s in samples) bw.Write(s);
        }

        private static string SanitizeFileName(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            foreach (var ch in raw)
            {
                sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
            }
            return sb.ToString();
        }

        private static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 3) + "...";
    }
}
