using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AvatarSkins
{
    /// <summary>Mapping of the game figure bones (Mixamo) to VRM humanoid bones.</summary>
    public static class BoneMap
    {
        /// <summary>VRM bone → game figure bone (without the "mixamorig:" prefix).</summary>
        public static readonly IReadOnlyList<KeyValuePair<string, string>> Pairs = new List<KeyValuePair<string, string>>
        {
            P("hips", "Hips"),
            P("spine", "Spine"),
            P("chest", "Spine1"),
            P("upperChest", "Spine2"),
            P("neck", "Neck"),
            P("head", "Head"),
            P("leftShoulder", "LeftShoulder"),
            P("leftUpperArm", "LeftArm"),
            P("leftLowerArm", "LeftForeArm"),
            P("leftHand", "LeftHand"),
            P("rightShoulder", "RightShoulder"),
            P("rightUpperArm", "RightArm"),
            P("rightLowerArm", "RightForeArm"),
            P("rightHand", "RightHand"),
            P("leftUpperLeg", "LeftUpLeg"),
            P("leftLowerLeg", "LeftLeg"),
            P("leftFoot", "LeftFoot"),
            P("leftToes", "LeftToeBase"),
            P("rightUpperLeg", "RightUpLeg"),
            P("rightLowerLeg", "RightLeg"),
            P("rightFoot", "RightFoot"),
            P("rightToes", "RightToeBase"),
            P("leftThumbProximal", "LeftHandThumb1"),
            P("leftThumbIntermediate", "LeftHandThumb2"),
            P("leftThumbDistal", "LeftHandThumb3"),
            P("leftIndexProximal", "LeftHandIndex1"),
            P("leftIndexIntermediate", "LeftHandIndex2"),
            P("leftIndexDistal", "LeftHandIndex3"),
            P("rightThumbProximal", "RightHandThumb1"),
            P("rightThumbIntermediate", "RightHandThumb2"),
            P("rightThumbDistal", "RightHandThumb3"),
            P("rightIndexProximal", "RightHandIndex1"),
            P("rightIndexIntermediate", "RightHandIndex2"),
            P("rightIndexDistal", "RightHandIndex3"),
        };

        public const string Prefix = "mixamorig:";

        /// <summary>
        /// The game figure only has thumb and index finger. The avatar's other fingers follow the index finger.
        /// </summary>
        public static string FingerSource(string vrmBone)
        {
            foreach (string f in new[] { "Middle", "Ring", "Little" })
            {
                int i = vrmBone.IndexOf(f, StringComparison.Ordinal);
                if (i > 0 && (vrmBone.StartsWith("left", StringComparison.Ordinal) || vrmBone.StartsWith("right", StringComparison.Ordinal)))
                    return vrmBone.Substring(0, i) + "Index" + vrmBone.Substring(i + f.Length);
            }
            return null;
        }

        /// <summary>
        /// If the avatar has no own bone for upperChest/chest, the next existing one takes over.
        /// Returns the game figure source (without prefix) for every VRM bone of the avatar.
        /// </summary>
        public static Dictionary<string, string> Resolve(ICollection<string> avatarBones)
        {
            var src = Pairs.ToDictionary(p => p.Key, p => p.Value);
            var res = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string b in avatarBones)
            {
                if (src.TryGetValue(b, out string s))
                    res[b] = s;
                else
                {
                    string f = FingerSource(b);
                    if (f != null && src.TryGetValue(f, out string fs))
                        res[b] = fs;
                }
            }
            // Without upperChest on the avatar, chest carries the top spine rotation (Spine2) so neck and arms fit.
            if (!avatarBones.Contains("upperChest") && res.ContainsKey("chest"))
                res["chest"] = "Spine2";
            return res;
        }

        /// <summary>Child bone per VRM bone for aligning the rest pose (direction bone → child).</summary>
        public static readonly IReadOnlyDictionary<string, string> DirectionChild = new Dictionary<string, string>
        {
            ["leftShoulder"] = "leftUpperArm", ["leftUpperArm"] = "leftLowerArm", ["leftLowerArm"] = "leftHand",
            ["rightShoulder"] = "rightUpperArm", ["rightUpperArm"] = "rightLowerArm", ["rightLowerArm"] = "rightHand",
            ["leftUpperLeg"] = "leftLowerLeg", ["leftLowerLeg"] = "leftFoot",
            ["rightUpperLeg"] = "rightLowerLeg", ["rightLowerLeg"] = "rightFoot",
            ["spine"] = "neck", ["chest"] = "neck", ["upperChest"] = "neck", ["neck"] = "head",
        };

        /// <summary>Forearm whose rest pose correction also applies to this bone, or null: the hand and the fingers turn with
        /// the arm. Without it the hands of avatars built with lowered arms (A pose: Mika) hang down.</summary>
        public static string FollowsArm(string vrmBone)
        {
            string side = vrmBone == null ? null : vrmBone.StartsWith("left", StringComparison.Ordinal) ? "left"
                : vrmBone.StartsWith("right", StringComparison.Ordinal) ? "right" : null;
            if (side == null)
                return null;
            string rest = vrmBone.Substring(side.Length);
            return new[] { "Hand", "Thumb", "Index", "Middle", "Ring", "Little" }.Any(f => rest.StartsWith(f, StringComparison.Ordinal))
                ? side + "LowerArm" : null;
        }

        private static KeyValuePair<string, string> P(string a, string b) => new KeyValuePair<string, string>(a, b);
    }

    /// <summary>Automatic size: scale the avatar so the head (or hips) sits as high above the feet as on the game figure.</summary>
    public static class SizeFit
    {
        /// <summary>"hips" (also old "huefte") → hips, otherwise head.</summary>
        public static string Bone(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            return m.StartsWith("h\u00fc") || m.StartsWith("hue") || m == "hips" ? "hips" : "head";
        }

        public static float Scale(float figureHeight, float avatarHeight, float fileFactor, float configFactor)
        {
            float f = (fileFactor > 0 ? fileFactor : 1f) * (configFactor > 0 ? configFactor : 1f);
            return avatarHeight > 1e-4f && figureHeight > 1e-4f ? figureHeight / avatarHeight * f : f;
        }
    }

    /// <summary>Cycle your own avatar by key: all files alphabetically, then the default figure ("").</summary>
    public static class AvatarCycle
    {
        public static bool IsAvatarFile(string f) =>
            f != null && (f.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase));

        /// <summary>Task 024: entries of the avatar list (sorted by name); "" = the game's figure, last.</summary>
        public static List<string> Choices(IEnumerable<string> files)
        {
            var list = (files ?? Enumerable.Empty<string>()).Where(IsAvatarFile)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            list.Add("");
            return list;
        }

        /// <summary>True if <paramref name="file"/> is the configured own avatar (with or without extension).</summary>
        public static bool IsCurrent(string file, string current)
        {
            string cur = (current ?? "").Trim();
            if (cur.Length > 0 && !Path.HasExtension(cur))
                cur += ".vrm";
            return string.Equals(file ?? "", cur, StringComparison.OrdinalIgnoreCase);
        }

        public static string Next(IEnumerable<string> files, string current)
        {
            var list = (files ?? Enumerable.Empty<string>()).Where(IsAvatarFile)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            list.Add("");
            string cur = (current ?? "").Trim();
            if (cur.Length > 0 && !Path.HasExtension(cur))
                cur += ".vrm";
            int i = list.FindIndex(f => string.Equals(f, cur, StringComparison.OrdinalIgnoreCase));
            return list[(i + 1) % list.Count];
        }
    }

    /// <summary>Which avatar file belongs to which player.</summary>
    public static class AvatarAssignment
    {
        /// <summary>"Name=File; Name2=File2" → dictionary (name case-insensitive).</summary>
        public static Dictionary<string, string> Parse(string config)
        {
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(config))
                return res;
            foreach (string part in config.Split(';', '\n'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0)
                    continue;
                string name = part.Substring(0, eq).Trim();
                string file = part.Substring(eq + 1).Trim();
                if (name.Length > 0 && file.Length > 0)
                    res[name] = file;
            }
            return res;
        }

        /// <summary>
        /// Is this your own player? The host's bots also count as local in the game; only the first local human counts.
        /// </summary>
        public static bool IsOwn(bool isLocal, bool isAi, int localHumanIndex) => isLocal && !isAi && localHumanIndex == 0;

        /// <summary>First n characters plus "…" for log lines; shorter texts stay as they are (a shared "Split.vrm" threw before).</summary>
        public static string Short(string s, int n = 12) => s == null ? "" : s.Length > n ? s.Substring(0, n) + "…" : s;

        /// <summary>Player name without rich text and without characters that are invalid in file names.</summary>
        public static string CleanName(string playerName)
        {
            if (string.IsNullOrEmpty(playerName))
                return "";
            var sb = new System.Text.StringBuilder();
            bool inTag = false;
            foreach (char c in playerName)
            {
                if (c == '<') { inTag = true; continue; }
                if (c == '>' && inTag) { inTag = false; continue; }
                if (!inTag)
                    sb.Append(c);
            }
            string s = sb.ToString().Trim();
            foreach (char bad in Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }))
                s = s.Replace(bad, '_');
            return s;
        }

        /// <summary>
        /// File for a player: first the assignment from the config, otherwise "&lt;player name&gt;.vrm" in the folder.
        /// <paramref name="existing"/> are the existing file names in the avatar folder. null if none matches.
        /// </summary>
        public static string Resolve(string playerName, IDictionary<string, string> assignment, IEnumerable<string> existing)
            => Resolve(playerName, false, null, assignment, existing);

        /// <summary>
        /// Like above; for your own player (<paramref name="isLocal"/>) <paramref name="ownFile"/> comes first,
        /// independent of the player name.
        /// </summary>
        public static string Resolve(string playerName, bool isLocal, string ownFile, IDictionary<string, string> assignment, IEnumerable<string> existing)
        {
            var files = new HashSet<string>(existing ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (isLocal && !string.IsNullOrWhiteSpace(ownFile))
            {
                string own = ownFile.Trim();
                string withExt = Path.HasExtension(own) ? own : own + ".vrm";
                string hit = files.FirstOrDefault(f => string.Equals(f, withExt, StringComparison.OrdinalIgnoreCase));
                if (hit != null)
                    return hit;
            }
            string clean = CleanName(playerName);
            if (clean.Length == 0)
                return null;
            if (assignment != null && assignment.TryGetValue(clean, out string mapped))
            {
                string withExt = Path.HasExtension(mapped) ? mapped : mapped + ".vrm";
                return files.FirstOrDefault(f => string.Equals(f, withExt, StringComparison.OrdinalIgnoreCase));
            }
            foreach (string ext in new[] { ".vrm", ".glb" })
            {
                string candidate = clean + ext;
                string hit = files.FirstOrDefault(f => string.Equals(f, candidate, StringComparison.OrdinalIgnoreCase));
                if (hit != null)
                    return hit;
            }
            return null;
        }
    }
}
