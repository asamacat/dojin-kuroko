using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace DojinKuroko.Core.Profiles
{
    public sealed class ProviderBinding
    {
        public string Adapter { get; set; } = "builtin";
        public string? BaseUrl { get; set; }
        public string? Command { get; set; }
        public string? ApiKeyEnv { get; set; }
    }

    public sealed class ExecutionProfile
    {
        public string Name { get; set; } = "default";
        public string Mode { get; set; } = "sequential";
        public int MaxParallel { get; set; } = 1;
        public int MemoryBudgetMb { get; set; } = 0;
        public string CacheDir { get; set; } = "./.kuroko-cache";
        public bool AvoidTmpfs { get; set; } = true;
        public Dictionary<string, ProviderBinding> Providers { get; } = new Dictionary<string, ProviderBinding>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Zero-dependency parser for profiles/*.yaml with ${ENV:-default} interpolation.
    /// Compatible with both netstandard2.1 (Unity) and net8.0 NativeAOT.
    /// </summary>
    public static class ProfileLoader
    {
        private static readonly Regex EnvPattern = new Regex(
            @"\$\{([A-Za-z_][A-Za-z0-9_]*)(?::-([^}]*))?\}",
            RegexOptions.Compiled);

        public static string ResolveProfilePath(string nameOrPath, string searchRoot)
        {
            if (File.Exists(nameOrPath))
                return Path.GetFullPath(nameOrPath);

            var cleanName = nameOrPath.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                ? nameOrPath
                : nameOrPath + ".yaml";

            var candidates = new[]
            {
                Path.Combine(searchRoot, "profiles", cleanName),
                Path.Combine(searchRoot, cleanName),
                Path.Combine(Directory.GetCurrentDirectory(), "profiles", cleanName),
            };

            foreach (var c in candidates)
            {
                if (File.Exists(c)) return Path.GetFullPath(c);
            }

            throw new FileNotFoundException($"Profile '{nameOrPath}' not found under profiles/.");
        }

        public static ExecutionProfile Load(string nameOrPath, string searchRoot)
        {
            var path = ResolveProfilePath(nameOrPath, searchRoot);
            var profile = new ExecutionProfile();

            string section = "";
            string currentProvider = "";

            foreach (var rawLine in File.ReadLines(path))
            {
                var line = StripComment(rawLine);
                if (string.IsNullOrWhiteSpace(line)) continue;

                int indent = CountLeadingSpaces(line);
                var trimmed = line.Trim();
                int colon = trimmed.IndexOf(':');
                if (colon <= 0) continue;

                var key = trimmed.Substring(0, colon).Trim();
                var rawVal = trimmed.Substring(colon + 1).Trim();
                var val = UnquoteAndExpand(rawVal);

                if (indent == 0)
                {
                    currentProvider = "";
                    if (key == "profile" && !string.IsNullOrEmpty(val))
                        profile.Name = val;
                    else
                        section = key;
                }
                else if (indent == 2)
                {
                    if (section == "execution")
                    {
                        switch (key)
                        {
                            case "mode": profile.Mode = val; break;
                            case "max_parallel":
                                if (int.TryParse(val, out var mp)) profile.MaxParallel = Math.Max(1, mp);
                                break;
                            case "memory_budget_mb":
                                if (int.TryParse(val, out var mb)) profile.MemoryBudgetMb = mb;
                                break;
                            case "cache_dir": profile.CacheDir = val; break;
                            case "avoid_tmpfs":
                                if (bool.TryParse(val, out var at)) profile.AvoidTmpfs = at;
                                break;
                        }
                    }
                    else if (section == "providers")
                    {
                        currentProvider = key;
                        if (!profile.Providers.ContainsKey(currentProvider))
                            profile.Providers[currentProvider] = new ProviderBinding();
                    }
                }
                else if (indent >= 4 && section == "providers" && !string.IsNullOrEmpty(currentProvider))
                {
                    var binding = profile.Providers[currentProvider];
                    switch (key)
                    {
                        case "adapter": binding.Adapter = val; break;
                        case "base_url": binding.BaseUrl = val; break;
                        case "command": binding.Command = val; break;
                        case "api_key_env": binding.ApiKeyEnv = val; break;
                    }
                }
            }

            return profile;
        }

        private static string StripComment(string line)
        {
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"') inQuotes = !inQuotes;
                else if (line[i] == '#' && !inQuotes)
                    return line.Substring(0, i);
            }
            return line;
        }

        private static int CountLeadingSpaces(string line)
        {
            int count = 0;
            while (count < line.Length && line[count] == ' ') count++;
            return count;
        }

        private static string UnquoteAndExpand(string raw)
        {
            var s = raw;
            if (s.Length >= 2 && ((s[0] == '"' && s[s.Length - 1] == '"') || (s[0] == '\'' && s[s.Length - 1] == '\'')))
                s = s.Substring(1, s.Length - 2);

            return EnvPattern.Replace(s, m =>
            {
                var envName = m.Groups[1].Value;
                var fallback = m.Groups[2].Success ? m.Groups[2].Value : "";
                var envVal = Environment.GetEnvironmentVariable(envName);
                return string.IsNullOrEmpty(envVal) ? fallback : envVal;
            });
        }
    }
}
