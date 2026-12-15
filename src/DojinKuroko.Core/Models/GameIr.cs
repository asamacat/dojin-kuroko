using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DojinKuroko.Core.Models
{
    public sealed class GameIrDocument
    {
        [JsonPropertyName("schema_version")]
        public string SchemaVersion { get; set; } = "1.0";

        [JsonPropertyName("project")]
        public ProjectMeta Project { get; set; } = new ProjectMeta();

        [JsonPropertyName("characters")]
        public Dictionary<string, CharacterDefinition> Characters { get; set; } = new Dictionary<string, CharacterDefinition>();

        [JsonPropertyName("assets")]
        public AssetCatalog? Assets { get; set; }

        [JsonPropertyName("scenes")]
        public Dictionary<string, SceneDefinition> Scenes { get; set; } = new Dictionary<string, SceneDefinition>();
    }

    public sealed class ProjectMeta
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("title")]
        public string Title { get; set; } = "";

        [JsonPropertyName("default_lang")]
        public string DefaultLang { get; set; } = "ja";

        [JsonPropertyName("entry_scene")]
        public string EntryScene { get; set; } = "";

        [JsonPropertyName("resolution")]
        public Resolution Resolution { get; set; } = new Resolution();

        [JsonPropertyName("flags")]
        public Dictionary<string, JsonElement>? Flags { get; set; }
    }

    public sealed class Resolution
    {
        [JsonPropertyName("width")]
        public int Width { get; set; } = 1920;

        [JsonPropertyName("height")]
        public int Height { get; set; } = 1080;
    }

    public sealed class CharacterDefinition
    {
        [JsonPropertyName("display_name")]
        public string DisplayName { get; set; } = "";

        [JsonPropertyName("name_color")]
        public string? NameColor { get; set; }

        [JsonPropertyName("speech_style")]
        public string? SpeechStyle { get; set; }

        [JsonPropertyName("image_profile")]
        public ImageProfile? ImageProfile { get; set; }

        [JsonPropertyName("voice_profile")]
        public VoiceProfile? VoiceProfile { get; set; }
    }

    public sealed class ImageProfile
    {
        [JsonPropertyName("base_prompt")]
        public string? BasePrompt { get; set; }

        [JsonPropertyName("negative_prompt")]
        public string? NegativePrompt { get; set; }

        [JsonPropertyName("loras")]
        public List<LoraRef>? Loras { get; set; }

        [JsonPropertyName("expressions")]
        public Dictionary<string, ExpressionAsset>? Expressions { get; set; }
    }

    public sealed class LoraRef
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("weight")]
        public double Weight { get; set; } = 1.0;
    }

    public sealed class ExpressionAsset
    {
        [JsonPropertyName("prompt_modifier")]
        public string? PromptModifier { get; set; }

        [JsonPropertyName("seed")]
        public long? Seed { get; set; }

        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("hash")]
        public string? Hash { get; set; }
    }

    public sealed class VoiceProfile
    {
        [JsonPropertyName("provider")]
        public string Provider { get; set; } = "irodori-tts";

        [JsonPropertyName("speaker_id")]
        public string? SpeakerId { get; set; }

        [JsonPropertyName("default_emotion")]
        public string DefaultEmotion { get; set; } = "neutral";

        [JsonPropertyName("speed")]
        public double Speed { get; set; } = 1.0;
    }

    public sealed class AssetCatalog
    {
        [JsonPropertyName("backgrounds")]
        public Dictionary<string, ImageAsset>? Backgrounds { get; set; }

        [JsonPropertyName("cgs")]
        public Dictionary<string, ImageAsset>? Cgs { get; set; }

        [JsonPropertyName("bgm")]
        public Dictionary<string, AudioAsset>? Bgm { get; set; }

        [JsonPropertyName("se")]
        public Dictionary<string, AudioAsset>? Se { get; set; }
    }

    public sealed class ImageAsset
    {
        [JsonPropertyName("prompt")]
        public string? Prompt { get; set; }

        [JsonPropertyName("negative_prompt")]
        public string? NegativePrompt { get; set; }

        [JsonPropertyName("seed")]
        public long? Seed { get; set; }

        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("hash")]
        public string? Hash { get; set; }
    }

    public sealed class AudioAsset
    {
        [JsonPropertyName("provider")]
        public string Provider { get; set; } = "ace";

        [JsonPropertyName("prompt")]
        public string? Prompt { get; set; }

        [JsonPropertyName("duration_sec")]
        public double? DurationSec { get; set; }

        [JsonPropertyName("loop")]
        public bool Loop { get; set; } = true;

        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("hash")]
        public string? Hash { get; set; }
    }

    public sealed class SceneDefinition
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("nodes")]
        public List<SceneNode> Nodes { get; set; } = new List<SceneNode>();
    }

    public sealed class SceneNode
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("type")]
        public string Type { get; set; } = "";

        [JsonPropertyName("asset_id")]
        public string? AssetId { get; set; }

        [JsonPropertyName("transition")]
        public string? Transition { get; set; }

        [JsonPropertyName("character_id")]
        public string? CharacterId { get; set; }

        [JsonPropertyName("expression")]
        public string? Expression { get; set; }

        [JsonPropertyName("slot")]
        public string? Slot { get; set; }

        [JsonPropertyName("visible")]
        public bool? Visible { get; set; }

        [JsonPropertyName("text")]
        public string? Text { get; set; }

        [JsonPropertyName("voice")]
        public VoiceRef? Voice { get; set; }

        [JsonPropertyName("options")]
        public List<ChoiceOption>? Options { get; set; }

        [JsonPropertyName("key")]
        public string? Key { get; set; }

        [JsonPropertyName("op")]
        public string? Op { get; set; }

        [JsonPropertyName("value")]
        public JsonElement? Value { get; set; }

        [JsonPropertyName("scene_id")]
        public string? SceneId { get; set; }

        [JsonPropertyName("condition")]
        public string? Condition { get; set; }

        [JsonPropertyName("action")]
        public string? Action { get; set; }

        [JsonPropertyName("fade_sec")]
        public double? FadeSec { get; set; }

        [JsonPropertyName("seconds")]
        public double? Seconds { get; set; }
    }

    public sealed class VoiceRef
    {
        [JsonPropertyName("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonPropertyName("emotion")]
        public string? Emotion { get; set; }

        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("hash")]
        public string? Hash { get; set; }
    }

    public sealed class ChoiceOption
    {
        [JsonPropertyName("label")]
        public string Label { get; set; } = "";

        [JsonPropertyName("jump_scene")]
        public string JumpScene { get; set; } = "";

        [JsonPropertyName("condition")]
        public string? Condition { get; set; }
    }

    public sealed class UnityBundleManifest
    {
        [JsonPropertyName("bundle_version")]
        public string BundleVersion { get; set; } = "1.0";

        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("project_title")]
        public string ProjectTitle { get; set; } = "";

        [JsonPropertyName("ir_file")]
        public string IrFile { get; set; } = "game.ir.json";

        [JsonPropertyName("ir_sha256")]
        public string IrSha256 { get; set; } = "";

        [JsonPropertyName("generated_at_utc")]
        public string GeneratedAtUtc { get; set; } = "";
    }

    public sealed class DoctorReport
    {
        [JsonPropertyName("os")]
        public string Os { get; set; } = "";

        [JsonPropertyName("cpu_cores")]
        public int CpuCores { get; set; }

        [JsonPropertyName("total_ram_mb")]
        public long TotalRamMb { get; set; }

        [JsonPropertyName("available_ram_mb")]
        public long AvailableRamMb { get; set; }

        [JsonPropertyName("swap_total_mb")]
        public long SwapTotalMb { get; set; }

        [JsonPropertyName("work_dir_free_mb")]
        public long WorkDirFreeMb { get; set; }

        [JsonPropertyName("work_dir_is_tmpfs")]
        public bool WorkDirIsTmpfs { get; set; }

        [JsonPropertyName("recommended_profile")]
        public string RecommendedProfile { get; set; } = "vm-micro";

        [JsonPropertyName("warnings")]
        public List<string> Warnings { get; set; } = new List<string>();
    }

    public sealed class PendingTask
    {
        [JsonPropertyName("task_id")]
        public string TaskId { get; set; } = "";

        [JsonPropertyName("kind")]
        public string Kind { get; set; } = "";

        [JsonPropertyName("target_role")]
        public string TargetRole { get; set; } = "";

        [JsonPropertyName("asset_ref")]
        public string AssetRef { get; set; } = "";

        [JsonPropertyName("content_hash")]
        public string ContentHash { get; set; } = "";

        [JsonPropertyName("prompt")]
        public string? Prompt { get; set; }

        [JsonPropertyName("status")]
        public string Status { get; set; } = "open";
    }

    public sealed class PendingTaskBoard
    {
        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("project_title")]
        public string ProjectTitle { get; set; } = "";

        [JsonPropertyName("total_pending")]
        public int TotalPending { get; set; }

        [JsonPropertyName("tasks")]
        public List<PendingTask> Tasks { get; set; } = new List<PendingTask>();
    }

    [JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(GameIrDocument))]
    [JsonSerializable(typeof(UnityBundleManifest))]
    [JsonSerializable(typeof(DoctorReport))]
    [JsonSerializable(typeof(PendingTaskBoard))]
    public sealed partial class GameIrJsonContext : JsonSerializerContext
    {
    }
}
