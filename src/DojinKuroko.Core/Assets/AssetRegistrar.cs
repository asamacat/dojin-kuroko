using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DojinKuroko.Core.Models;

namespace DojinKuroko.Core.Assets
{
    public static class AssetRegistrar
    {
        private static readonly Regex VoiceNodePattern = new Regex(
            @"^scenes\.([^\.]+)\.nodes\[(\d+)\]\.voice$",
            RegexOptions.Compiled);

        /// <summary>
        /// Registers a generated asset file path (e.g. from host AI agent tools, Irodori-CPU, or Anima-CPU)
        /// into the specified asset_ref inside game.ir.json.
        /// </summary>
        public static void Register(string irPath, string assetRef, string relativeAssetPath, string? contentHash = null)
        {
            if (!File.Exists(irPath))
                throw new FileNotFoundException($"Game IR file not found: {irPath}");

            var json = File.ReadAllText(irPath, Encoding.UTF8);
            var doc = JsonSerializer.Deserialize(json, GameIrJsonContext.Default.GameIrDocument)
                ?? throw new InvalidDataException("Failed to deserialize Game IR JSON.");

            if (assetRef.StartsWith("assets.backgrounds.", StringComparison.Ordinal))
            {
                var key = assetRef.Substring("assets.backgrounds.".Length);
                if (doc.Assets?.Backgrounds == null || !doc.Assets.Backgrounds.TryGetValue(key, out var bg))
                    throw new ArgumentException($"Background '{key}' not found in assets.backgrounds.");
                bg.Path = relativeAssetPath;
                if (!string.IsNullOrWhiteSpace(contentHash)) bg.Hash = contentHash;
            }
            else if (assetRef.StartsWith("assets.cgs.", StringComparison.Ordinal))
            {
                var key = assetRef.Substring("assets.cgs.".Length);
                if (doc.Assets?.Cgs == null || !doc.Assets.Cgs.TryGetValue(key, out var cg))
                    throw new ArgumentException($"CG '{key}' not found in assets.cgs.");
                cg.Path = relativeAssetPath;
                if (!string.IsNullOrWhiteSpace(contentHash)) cg.Hash = contentHash;
            }
            else if (assetRef.StartsWith("assets.bgm.", StringComparison.Ordinal))
            {
                var key = assetRef.Substring("assets.bgm.".Length);
                if (doc.Assets?.Bgm == null || !doc.Assets.Bgm.TryGetValue(key, out var bgm))
                    throw new ArgumentException($"BGM '{key}' not found in assets.bgm.");
                bgm.Path = relativeAssetPath;
                if (!string.IsNullOrWhiteSpace(contentHash)) bgm.Hash = contentHash;
            }
            else if (assetRef.StartsWith("assets.se.", StringComparison.Ordinal))
            {
                var key = assetRef.Substring("assets.se.".Length);
                if (doc.Assets?.Se == null || !doc.Assets.Se.TryGetValue(key, out var se))
                    throw new ArgumentException($"SE '{key}' not found in assets.se.");
                se.Path = relativeAssetPath;
                if (!string.IsNullOrWhiteSpace(contentHash)) se.Hash = contentHash;
            }
            else if (assetRef.StartsWith("characters.", StringComparison.Ordinal))
            {
                // Format: characters.<char_id>.expressions.<expr_id>
                var parts = assetRef.Split('.');
                if (parts.Length != 4 || parts[2] != "expressions")
                    throw new ArgumentException($"Invalid character expression ref: '{assetRef}'. Expected 'characters.<id>.expressions.<expr>'.");

                var charId = parts[1];
                var exprId = parts[3];
                if (!doc.Characters.TryGetValue(charId, out var ch) ||
                    ch.ImageProfile?.Expressions == null ||
                    !ch.ImageProfile.Expressions.TryGetValue(exprId, out var expr))
                {
                    throw new ArgumentException($"Expression '{exprId}' for character '{charId}' not found.");
                }

                expr.Path = relativeAssetPath;
                if (!string.IsNullOrWhiteSpace(contentHash)) expr.Hash = contentHash;
            }
            else
            {
                var m = VoiceNodePattern.Match(assetRef);
                if (!m.Success)
                    throw new ArgumentException($"Unsupported asset_ref format: '{assetRef}'.");

                var sceneId = m.Groups[1].Value;
                var nodeIdx = int.Parse(m.Groups[2].Value);
                if (!doc.Scenes.TryGetValue(sceneId, out var scene) || nodeIdx < 0 || nodeIdx >= scene.Nodes.Count)
                    throw new ArgumentException($"Scene/node not found for '{assetRef}'.");

                var node = scene.Nodes[nodeIdx];
                if (node.Type != "say")
                    throw new ArgumentException($"Target node '{assetRef}' is '{node.Type}', expected 'say'.");

                node.Voice ??= new VoiceRef { Enabled = true };
                node.Voice.Path = relativeAssetPath;
                if (!string.IsNullOrWhiteSpace(contentHash)) node.Voice.Hash = contentHash;
            }

            var updated = JsonSerializer.Serialize(doc, GameIrJsonContext.Default.GameIrDocument);
            File.WriteAllText(irPath, updated, Encoding.UTF8);
        }
    }
}
