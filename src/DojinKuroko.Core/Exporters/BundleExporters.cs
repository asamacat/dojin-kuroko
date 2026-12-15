using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DojinKuroko.Core.Models;

namespace DojinKuroko.Core.Exporters
{
    public static class BundleExporters
    {
        public static void ExportHtml5(string irPath, string webRuntimeDir, string outDir)
        {
            if (!Directory.Exists(webRuntimeDir))
                throw new DirectoryNotFoundException($"web-runtime directory not found: {webRuntimeDir}");

            Directory.CreateDirectory(outDir);

            foreach (var file in new[] { "index.html", "style.css", "player.js" })
            {
                var src = Path.Combine(webRuntimeDir, file);
                if (!File.Exists(src))
                    throw new FileNotFoundException($"Required web-runtime file missing: {src}");
                File.Copy(src, Path.Combine(outDir, file), overwrite: true);
            }

            File.Copy(irPath, Path.Combine(outDir, "game.ir.json"), overwrite: true);
            CopyReferencedAssetsIfPresent(Path.GetDirectoryName(Path.GetFullPath(irPath)) ?? ".", outDir);
        }

        public static UnityBundleManifest ExportUnity(GameIrDocument doc, string irPath, string outDir)
        {
            Directory.CreateDirectory(outDir);

            var irBytes = File.ReadAllBytes(irPath);
            var destIr = Path.Combine(outDir, "game.ir.json");
            File.WriteAllBytes(destIr, irBytes);

            CopyReferencedAssetsIfPresent(Path.GetDirectoryName(Path.GetFullPath(irPath)) ?? ".", outDir);

            string shaHex;
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(irBytes);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                shaHex = sb.ToString();
            }

            var manifest = new UnityBundleManifest
            {
                BundleVersion = "1.0",
                ProjectId = doc.Project.Id,
                ProjectTitle = doc.Project.Title,
                IrFile = "game.ir.json",
                IrSha256 = shaHex,
                GeneratedAtUtc = DateTime.UtcNow.ToString("O"),
            };

            var manifestJson = JsonSerializer.Serialize(manifest, GameIrJsonContext.Default.UnityBundleManifest);
            File.WriteAllText(Path.Combine(outDir, "kuroko-bundle.json"), manifestJson, Encoding.UTF8);
            return manifest;
        }

        private static void CopyReferencedAssetsIfPresent(string srcRoot, string outDir)
        {
            var srcAssets = Path.Combine(srcRoot, "assets");
            if (!Directory.Exists(srcAssets)) return;

            var destAssets = Path.Combine(outDir, "assets");
            foreach (var dir in Directory.GetDirectories(srcAssets, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(srcAssets, dir);
                Directory.CreateDirectory(Path.Combine(destAssets, rel));
            }

            foreach (var file in Directory.GetFiles(srcAssets, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(srcAssets, file);
                var target = Path.Combine(destAssets, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }
    }
}
