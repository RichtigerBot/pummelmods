using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>Reads a glb container (binary glTF 2.0): JSON part and binary buffer, plus accessor access.</summary>
    public sealed class Glb
    {
        private const uint Magic = 0x46546C67;
        private const uint ChunkJson = 0x4E4F534A;
        private const uint ChunkBin = 0x004E4942;

        public JObject Json { get; }
        public byte[] Bin { get; }

        private Glb(JObject json, byte[] bin)
        {
            Json = json;
            Bin = bin ?? new byte[0];
        }

        public static Glb Parse(byte[] data)
        {
            if (data == null || data.Length < 20)
                throw new InvalidDataException("File too short for glb.");
            if (BitConverter.ToUInt32(data, 0) != Magic)
                throw new InvalidDataException("Not a glb file (magic missing).");
            if (BitConverter.ToUInt32(data, 4) != 2)
                throw new InvalidDataException("Only glTF 2.0 is supported.");
            int length = (int)Math.Min(BitConverter.ToUInt32(data, 8), (uint)data.Length);
            int off = 12;
            JObject json = null;
            byte[] bin = null;
            while (off + 8 <= length)
            {
                int clen = (int)BitConverter.ToUInt32(data, off);
                uint ctype = BitConverter.ToUInt32(data, off + 4);
                if (off + 8 + clen > length)
                    throw new InvalidDataException("glb chunk extends past the end of the file.");
                if (ctype == ChunkJson)
                    json = JObject.Parse(Encoding.UTF8.GetString(data, off + 8, clen));
                else if (ctype == ChunkBin)
                {
                    bin = new byte[clen];
                    Buffer.BlockCopy(data, off + 8, bin, 0, clen);
                }
                off += 8 + clen;
            }
            if (json == null)
                throw new InvalidDataException("glb without JSON part.");
            return new Glb(json, bin);
        }

        /// <summary>Only the JSON part of a glb file (the binary buffer is not read).</summary>
        public static JObject ReadJson(Stream s)
        {
            var head = new byte[20];
            if (s.Read(head, 0, 20) != 20 || BitConverter.ToUInt32(head, 0) != Magic)
                throw new InvalidDataException("Not a glb file (magic missing).");
            int clen = (int)BitConverter.ToUInt32(head, 12);
            if (BitConverter.ToUInt32(head, 16) != ChunkJson || clen <= 0 || clen > 64 * 1024 * 1024)
                throw new InvalidDataException("glb without JSON part.");
            var buf = new byte[clen];
            int got = 0;
            while (got < clen)
            {
                int n = s.Read(buf, got, clen - got);
                if (n <= 0)
                    throw new InvalidDataException("glb JSON part cut off.");
                got += n;
            }
            return JObject.Parse(Encoding.UTF8.GetString(buf));
        }

        /// <summary>Triangles of all triangle primitives (mode 4), counted like the loader and the server.</summary>
        public static int TriangleCount(JObject json)
        {
            var acc = json["accessors"] as JArray;
            int tris = 0;
            if (acc == null || !(json["meshes"] is JArray meshes))
                return 0;
            foreach (var mesh in meshes)
                foreach (var prim in mesh["primitives"] as JArray ?? new JArray())
                {
                    if ((int?)prim["mode"] is int mode && mode != 4)
                        continue;
                    int? src = (int?)prim["indices"] ?? (int?)prim["attributes"]?["POSITION"];
                    if (src is int i && i >= 0 && i < acc.Count)
                        tris += ((int?)acc[i]["count"] ?? 0) / 3;
                }
            return tris;
        }

        public static int ComponentCount(string type)
        {
            switch (type)
            {
                case "SCALAR": return 1;
                case "VEC2": return 2;
                case "VEC3": return 3;
                case "VEC4": return 4;
                case "MAT4": return 16;
                default: throw new InvalidDataException("Accessor type not supported: " + type);
            }
        }

        private static int ComponentSize(int componentType)
        {
            switch (componentType)
            {
                case 5120: case 5121: return 1;
                case 5122: case 5123: return 2;
                case 5125: case 5126: return 4;
                default: throw new InvalidDataException("Component type not supported: " + componentType);
            }
        }

        /// <summary>Accessor as float[] (count * components). Normalised integers are mapped to 0..1 or -1..1.</summary>
        public float[] ReadFloats(int accessorIndex)
        {
            var acc = (JObject)Json["accessors"][accessorIndex];
            int count = (int)acc["count"];
            int comps = ComponentCount((string)acc["type"]);
            int ctype = (int)acc["componentType"];
            bool normalized = (bool?)acc["normalized"] ?? false;
            var result = new float[count * comps];
            int csize = ComponentSize(ctype);
            if (acc["bufferView"] != null) // without one: all 0 (spec), only the sparse values below
            {
                var view = (JObject)Json["bufferViews"][(int)acc["bufferView"]];
                int baseOff = ((int?)view["byteOffset"] ?? 0) + ((int?)acc["byteOffset"] ?? 0);
                int stride = (int?)view["byteStride"] ?? comps * csize;
                for (int i = 0; i < count; i++)
                {
                    int o = baseOff + i * stride;
                    for (int c = 0; c < comps; c++)
                        result[i * comps + c] = ReadComponent(o + c * csize, ctype, normalized);
                }
            }
            // sparse: only the changed elements (Blender writes morph targets like this)
            if (acc["sparse"] is JObject sparse)
            {
                int n = (int)sparse["count"];
                var si = (JObject)sparse["indices"];
                var sv = (JObject)sparse["values"];
                var iview = (JObject)Json["bufferViews"][(int)si["bufferView"]];
                var vview = (JObject)Json["bufferViews"][(int)sv["bufferView"]];
                int ioff = ((int?)iview["byteOffset"] ?? 0) + ((int?)si["byteOffset"] ?? 0);
                int voff = ((int?)vview["byteOffset"] ?? 0) + ((int?)sv["byteOffset"] ?? 0);
                int itype = (int)si["componentType"];
                int isize = ComponentSize(itype);
                for (int k = 0; k < n; k++)
                {
                    int target = (int)ReadComponent(ioff + k * isize, itype, false);
                    if (target < 0 || target >= count)
                        throw new InvalidDataException("Sparse index outside the accessor.");
                    for (int c = 0; c < comps; c++)
                        result[target * comps + c] = ReadComponent(voff + (k * comps + c) * csize, ctype, normalized);
                }
            }
            return result;
        }

        /// <summary>Accessor as int[] (indices, joint numbers).</summary>
        public int[] ReadInts(int accessorIndex)
        {
            var acc = (JObject)Json["accessors"][accessorIndex];
            int count = (int)acc["count"];
            int comps = ComponentCount((string)acc["type"]);
            int ctype = (int)acc["componentType"];
            var result = new int[count * comps];
            if (acc["bufferView"] == null)
                return result;
            var view = (JObject)Json["bufferViews"][(int)acc["bufferView"]];
            int baseOff = ((int?)view["byteOffset"] ?? 0) + ((int?)acc["byteOffset"] ?? 0);
            int csize = ComponentSize(ctype);
            int stride = (int?)view["byteStride"] ?? comps * csize;
            for (int i = 0; i < count; i++)
            {
                int o = baseOff + i * stride;
                for (int c = 0; c < comps; c++)
                {
                    int p = o + c * csize;
                    switch (ctype)
                    {
                        case 5121: result[i * comps + c] = Bin[p]; break;
                        case 5120: result[i * comps + c] = (sbyte)Bin[p]; break;
                        case 5123: result[i * comps + c] = BitConverter.ToUInt16(Bin, p); break;
                        case 5122: result[i * comps + c] = BitConverter.ToInt16(Bin, p); break;
                        case 5125: result[i * comps + c] = (int)BitConverter.ToUInt32(Bin, p); break;
                        case 5126: result[i * comps + c] = (int)BitConverter.ToSingle(Bin, p); break;
                    }
                }
            }
            return result;
        }

        private float ReadComponent(int p, int ctype, bool normalized)
        {
            switch (ctype)
            {
                case 5126: return BitConverter.ToSingle(Bin, p);
                case 5121: return normalized ? Bin[p] / 255f : Bin[p];
                case 5120: return normalized ? Math.Max((sbyte)Bin[p] / 127f, -1f) : (sbyte)Bin[p];
                case 5123: { ushort v = BitConverter.ToUInt16(Bin, p); return normalized ? v / 65535f : v; }
                case 5122: { short v = BitConverter.ToInt16(Bin, p); return normalized ? Math.Max(v / 32767f, -1f) : v; }
                case 5125: return BitConverter.ToUInt32(Bin, p);
                default: throw new InvalidDataException("Component type not supported: " + ctype);
            }
        }

        /// <summary>Bytes of a bufferView (e.g. an embedded image).</summary>
        public byte[] ReadView(int viewIndex)
        {
            var view = (JObject)Json["bufferViews"][viewIndex];
            int off = (int?)view["byteOffset"] ?? 0;
            int len = (int)view["byteLength"];
            var r = new byte[len];
            Buffer.BlockCopy(Bin, off, r, 0, len);
            return r;
        }

        /// <summary>
        /// Humanoid mapping (VRM bone name → node index) from VRM 0.x (<c>extensions.VRM</c>)
        /// or VRM 1.0 (<c>extensions.VRMC_vrm</c>). Empty if there is none.
        /// </summary>
        public Dictionary<string, int> HumanBones()
        {
            var res = new Dictionary<string, int>(StringComparer.Ordinal);
            var ext = Json["extensions"] as JObject;
            if (ext == null)
                return res;
            if (ext["VRM"]?["humanoid"]?["humanBones"] is JArray v0)
            {
                foreach (var b in v0)
                {
                    string name = (string)b["bone"];
                    int? node = (int?)b["node"];
                    if (name != null && node.HasValue && node.Value >= 0)
                        res[name] = node.Value;
                }
            }
            else if (ext["VRMC_vrm"]?["humanoid"]?["humanBones"] is JObject v1)
            {
                foreach (var p in v1.Properties())
                {
                    int? node = (int?)p.Value["node"];
                    if (node.HasValue && node.Value >= 0)
                        res[p.Name] = node.Value;
                }
            }
            return res;
        }
    }
}
