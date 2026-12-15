using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using DojinKuroko.Core.Models;

namespace DojinKuroko.Core.Validation
{
    public sealed class ValidationResult
    {
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> PendingAssets { get; } = new List<string>();
        public bool IsValid => Errors.Count == 0;
    }

    public static class GameIrValidator
    {
        public static ValidationResult Validate(GameIrDocument doc)
        {
            var result = new ValidationResult();

            if (doc.SchemaVersion != "1.0")
            {
                result.Errors.Add($"Unsupported schema_version '{doc.SchemaVersion}'. Expected '1.0'.");
            }

            if (string.IsNullOrWhiteSpace(doc.Project.Id))
                result.Errors.Add("project.id is required.");

            if (string.IsNullOrWhiteSpace(doc.Project.Title))
                result.Errors.Add("project.title is required.");

            if (doc.Scenes.Count == 0)
            {
                result.Errors.Add("At least one scene is required.");
                return result;
            }

            if (string.IsNullOrWhiteSpace(doc.Project.EntryScene) || !doc.Scenes.ContainsKey(doc.Project.EntryScene))
            {
                result.Errors.Add($"project.entry_scene '{doc.Project.EntryScene}' does not exist in scenes.");
            }

            // Check pending catalog assets
            if (doc.Assets?.Backgrounds != null)
            {
                foreach (var kv in doc.Assets.Backgrounds)
                {
                    if (string.IsNullOrWhiteSpace(kv.Value.Path))
                        result.PendingAssets.Add($"bg:{kv.Key} (hash:{ComputeHash("bg", kv.Key, kv.Value.Prompt ?? "")})");
                }
            }

            if (doc.Assets?.Cgs != null)
            {
                foreach (var kv in doc.Assets.Cgs)
                {
                    if (string.IsNullOrWhiteSpace(kv.Value.Path))
                        result.PendingAssets.Add($"cg:{kv.Key} (hash:{ComputeHash("cg", kv.Key, kv.Value.Prompt ?? "")})");
                }
            }

            if (doc.Assets?.Bgm != null)
            {
                foreach (var kv in doc.Assets.Bgm)
                {
                    if (string.IsNullOrWhiteSpace(kv.Value.Path))
                        result.PendingAssets.Add($"bgm:{kv.Key} (hash:{ComputeHash("bgm", kv.Key, kv.Value.Prompt ?? "")})");
                }
            }

            // Check character expressions
            foreach (var ch in doc.Characters)
            {
                if (ch.Value.ImageProfile?.Expressions != null)
                {
                    foreach (var expr in ch.Value.ImageProfile.Expressions)
                    {
                        if (string.IsNullOrWhiteSpace(expr.Value.Path))
                        {
                            var hash = ComputeHash("sprite", ch.Key, expr.Key, ch.Value.ImageProfile.BasePrompt ?? "", expr.Value.PromptModifier ?? "");
                            result.PendingAssets.Add($"sprite:{ch.Key}/{expr.Key} (hash:{hash})");
                        }
                    }
                }
            }

            // Validate every scene node
            foreach (var sceneKv in doc.Scenes)
            {
                var sceneId = sceneKv.Key;
                var scene = sceneKv.Value;
                if (scene.Nodes.Count == 0)
                {
                    result.Errors.Add($"Scene '{sceneId}' has no nodes.");
                    continue;
                }

                for (int i = 0; i < scene.Nodes.Count; i++)
                {
                    var node = scene.Nodes[i];
                    var loc = $"scenes.{sceneId}.nodes[{i}]";

                    switch (node.Type)
                    {
                        case "bg":
                            if (string.IsNullOrWhiteSpace(node.AssetId))
                                result.Errors.Add($"{loc}: bg node requires asset_id.");
                            else if (doc.Assets?.Backgrounds == null || !doc.Assets.Backgrounds.ContainsKey(node.AssetId))
                                result.Errors.Add($"{loc}: background '{node.AssetId}' is not defined in assets.backgrounds.");
                            break;

                        case "sprite":
                            if (string.IsNullOrWhiteSpace(node.CharacterId) || !doc.Characters.ContainsKey(node.CharacterId))
                            {
                                result.Errors.Add($"{loc}: character_id '{node.CharacterId}' is not defined in characters.");
                            }
                            else if (node.Visible != false)
                            {
                                var expr = string.IsNullOrWhiteSpace(node.Expression) ? "neutral" : node.Expression;
                                var exprs = doc.Characters[node.CharacterId].ImageProfile?.Expressions;
                                if (exprs != null && exprs.Count > 0 && !exprs.ContainsKey(expr))
                                    result.Warnings.Add($"{loc}: expression '{expr}' is not listed under characters.{node.CharacterId}.image_profile.expressions.");
                            }
                            break;

                        case "cg":
                            if (node.Visible != false && !string.IsNullOrWhiteSpace(node.AssetId))
                            {
                                if (doc.Assets?.Cgs == null || !doc.Assets.Cgs.ContainsKey(node.AssetId))
                                    result.Errors.Add($"{loc}: cg '{node.AssetId}' is not defined in assets.cgs.");
                            }
                            break;

                        case "say":
                            if (string.IsNullOrWhiteSpace(node.Text))
                                result.Errors.Add($"{loc}: say node requires non-empty text.");
                            if (!string.IsNullOrWhiteSpace(node.CharacterId) && !doc.Characters.ContainsKey(node.CharacterId))
                                result.Errors.Add($"{loc}: character_id '{node.CharacterId}' is not defined in characters.");
                            break;

                        case "choice":
                            if (node.Options == null || node.Options.Count == 0)
                            {
                                result.Errors.Add($"{loc}: choice node requires at least one option.");
                            }
                            else
                            {
                                foreach (var opt in node.Options)
                                {
                                    if (string.IsNullOrWhiteSpace(opt.JumpScene) || !doc.Scenes.ContainsKey(opt.JumpScene))
                                        result.Errors.Add($"{loc}: choice jump_scene '{opt.JumpScene}' does not exist.");
                                }
                            }
                            break;

                        case "jump":
                            if (string.IsNullOrWhiteSpace(node.SceneId) || !doc.Scenes.ContainsKey(node.SceneId))
                                result.Errors.Add($"{loc}: jump scene_id '{node.SceneId}' does not exist.");
                            break;

                        case "bgm":
                            if (node.Action != "stop" && !string.IsNullOrWhiteSpace(node.AssetId))
                            {
                                if (doc.Assets?.Bgm == null || !doc.Assets.Bgm.ContainsKey(node.AssetId))
                                    result.Errors.Add($"{loc}: bgm '{node.AssetId}' is not defined in assets.bgm.");
                            }
                            break;

                        case "se":
                            if (string.IsNullOrWhiteSpace(node.AssetId) || doc.Assets?.Se == null || !doc.Assets.Se.ContainsKey(node.AssetId))
                                result.Errors.Add($"{loc}: se '{node.AssetId}' is not defined in assets.se.");
                            break;

                        case "set_flag":
                            if (string.IsNullOrWhiteSpace(node.Key))
                                result.Errors.Add($"{loc}: set_flag requires key.");
                            break;

                        case "wait":
                            if (node.Seconds == null || node.Seconds <= 0)
                                result.Errors.Add($"{loc}: wait requires seconds > 0.");
                            break;

                        default:
                            result.Errors.Add($"{loc}: unknown node type '{node.Type}'.");
                            break;
                    }
                }
            }

            return result;
        }

        public static string ComputeHash(params string[] parts)
        {
            using var sha = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes(string.Join("|", parts));
            var digest = sha.ComputeHash(bytes);
            var sb = new StringBuilder(16);
            for (int i = 0; i < 8; i++)
                sb.Append(digest[i].ToString("x2"));
            return sb.ToString();
        }
    }
}
