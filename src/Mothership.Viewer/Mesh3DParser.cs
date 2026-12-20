using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mothership.Viewer;

public readonly record struct Vec3(double X, double Y, double Z);
public readonly record struct TriIndex(int A, int B, int C);
public sealed record SubmeshInfo(string Name, int VertexCount, int TriangleCount);
public sealed record TextureRefInfo(string Name, string FileName, bool ExistsOnDisk);

public sealed class Mesh3DData
{
    public string FilePath { get; set; } = "";
    public string FormatName { get; set; } = "3D Model";
    public List<Vec3> Vertices { get; } = [];
    public List<TriIndex> Triangles { get; } = [];
    public List<Vec3> NormalizedVertices { get; } = [];
    public List<SubmeshInfo> Submeshes { get; } = [];
    public List<string> Materials { get; } = [];
    public List<TextureRefInfo> Textures { get; } = [];
    public List<string> Bones { get; } = [];
    public List<string> Animations { get; } = [];
    public Dictionary<string, string> Metadata { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int UvCount { get; set; }
    public int NormalCount { get; set; }
    public Vec3 BBoxMin { get; private set; }
    public Vec3 BBoxMax { get; private set; }
    public Vec3 Dimensions { get; private set; }
    public Vec3 Center { get; private set; }
    public double Radius { get; private set; } = 1.0;

    public void FinalizeBounds()
    {
        NormalizedVertices.Clear();
        if (Vertices.Count == 0) return;

        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        foreach (var v in Vertices)
        {
            if (double.IsNaN(v.X) || double.IsNaN(v.Y) || double.IsNaN(v.Z)) continue;
            if (v.X < minX) minX = v.X; if (v.X > maxX) maxX = v.X;
            if (v.Y < minY) minY = v.Y; if (v.Y > maxY) maxY = v.Y;
            if (v.Z < minZ) minZ = v.Z; if (v.Z > maxZ) maxZ = v.Z;
        }

        if (minX > maxX) return;

        BBoxMin = new Vec3(minX, minY, minZ);
        BBoxMax = new Vec3(maxX, maxY, maxZ);
        double dx = maxX - minX, dy = maxY - minY, dz = maxZ - minZ;
        Dimensions = new Vec3(dx, dy, dz);
        double cx = (minX + maxX) * 0.5, cy = (minY + maxY) * 0.5, cz = (minZ + maxZ) * 0.5;
        Center = new Vec3(cx, cy, cz);

        double maxSpan = Math.Max(dx, Math.Max(dy, dz));
        Radius = maxSpan > 1e-6 ? maxSpan * 0.5 : 1.0;
        double inv = 1.0 / Radius;

        NormalizedVertices.Capacity = Vertices.Count;
        foreach (var v in Vertices)
            NormalizedVertices.Add(new Vec3((v.X - cx) * inv, (v.Y - cy) * inv, (v.Z - cz) * inv));
    }
}

/// <summary>
/// Pure .NET 10 zero-dependency 3D model parsers supporting Kaydara FBX (Binary 6.x/7.5+ &amp; ASCII),
/// Wavefront OBJ, Binary/ASCII STL, glTF 2.0 / GLB, and Stanford PLY.
/// </summary>
public static class Mesh3DParser
{
    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".fbx", ".obj", ".stl", ".gltf", ".glb", ".ply",
    };

    public static Mesh3DData Load(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var mesh = ext switch
        {
            ".fbx" => ParseFbx(filePath),
            ".obj" => ParseObj(filePath),
            ".stl" => ParseStl(filePath),
            ".glb" or ".gltf" => ParseGltf(filePath),
            ".ply" => ParsePly(filePath),
            _ => throw new NotSupportedException($"Unsupported 3D format: {ext}"),
        };
        mesh.FilePath = filePath;
        mesh.FinalizeBounds();
        return mesh;
    }

    // ------------------------------------------------------------------
    // 1. WAVEFRONT OBJ
    // ------------------------------------------------------------------
    private static Mesh3DData ParseObj(string filePath)
    {
        var mesh = new Mesh3DData { FormatName = "Wavefront OBJ" };
        string currentGroup = Path.GetFileNameWithoutExtension(filePath);
        int groupTris = 0;
        var matSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in File.ReadLines(filePath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#') continue;

            if (line.StartsWith("v ", StringComparison.Ordinal))
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length >= 4 &&
                    TryD(p[1], out double x) && TryD(p[2], out double y) && TryD(p[3], out double z))
                {
                    mesh.Vertices.Add(new Vec3(x, y, z));
                }
            }
            else if (line.StartsWith("vt ", StringComparison.Ordinal))
            {
                mesh.UvCount++;
            }
            else if (line.StartsWith("vn ", StringComparison.Ordinal))
            {
                mesh.NormalCount++;
            }
            else if (line.StartsWith("f ", StringComparison.Ordinal))
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 4) continue;
                var idx = new List<int>(p.Length - 1);
                for (int i = 1; i < p.Length; i++)
                {
                    var tok = p[i];
                    int slash = tok.IndexOf('/');
                    var vPart = slash >= 0 ? tok[..slash] : tok;
                    if (int.TryParse(vPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int vi))
                    {
                        int zeroIdx = vi < 0 ? mesh.Vertices.Count + vi : vi - 1;
                        if (zeroIdx >= 0 && zeroIdx < mesh.Vertices.Count)
                            idx.Add(zeroIdx);
                    }
                }
                for (int i = 1; i < idx.Count - 1; i++)
                {
                    mesh.Triangles.Add(new TriIndex(idx[0], idx[i], idx[i + 1]));
                    groupTris++;
                }
            }
            else if (line.StartsWith("o ", StringComparison.Ordinal) || line.StartsWith("g ", StringComparison.Ordinal))
            {
                if (groupTris > 0)
                    mesh.Submeshes.Add(new SubmeshInfo(currentGroup, 0, groupTris));
                currentGroup = line[2..].Trim();
                groupTris = 0;
            }
            else if (line.StartsWith("usemtl ", StringComparison.Ordinal))
            {
                var m = line[7..].Trim();
                if (m.Length > 0 && matSet.Add(m))
                    mesh.Materials.Add(m);
            }
        }

        if (groupTris > 0)
            mesh.Submeshes.Add(new SubmeshInfo(currentGroup, mesh.Vertices.Count, groupTris));
        return mesh;
    }

    // ------------------------------------------------------------------
    // 2. BINARY & ASCII STL
    // ------------------------------------------------------------------
    private static Mesh3DData ParseStl(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        bool isBinary = false;
        if (bytes.Length >= 84)
        {
            uint triCount = BitConverter.ToUInt32(bytes, 80);
            long expected = 84L + triCount * 50L;
            if (expected == bytes.Length)
                isBinary = true;
        }

        var mesh = new Mesh3DData { FormatName = isBinary ? "STL (Binary)" : "STL (ASCII)" };
        if (isBinary)
        {
            uint triCount = BitConverter.ToUInt32(bytes, 80);
            int pos = 84;
            for (uint i = 0; i < triCount && pos + 50 <= bytes.Length; i++)
            {
                pos += 12; // normal
                int bIdx = mesh.Vertices.Count;
                for (int v = 0; v < 3; v++)
                {
                    float x = BitConverter.ToSingle(bytes, pos);
                    float y = BitConverter.ToSingle(bytes, pos + 4);
                    float z = BitConverter.ToSingle(bytes, pos + 8);
                    pos += 12;
                    mesh.Vertices.Add(new Vec3(x, y, z));
                }
                mesh.Triangles.Add(new TriIndex(bIdx, bIdx + 1, bIdx + 2));
                pos += 2; // attr
            }
        }
        else
        {
            var faceVerts = new List<int>(3);
            foreach (var rawLine in File.ReadLines(filePath))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("vertex ", StringComparison.OrdinalIgnoreCase))
                {
                    var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 4 && TryD(p[1], out double x) && TryD(p[2], out double y) && TryD(p[3], out double z))
                    {
                        faceVerts.Add(mesh.Vertices.Count);
                        mesh.Vertices.Add(new Vec3(x, y, z));
                        if (faceVerts.Count == 3)
                        {
                            mesh.Triangles.Add(new TriIndex(faceVerts[0], faceVerts[1], faceVerts[2]));
                            faceVerts.Clear();
                        }
                    }
                }
            }
        }

        mesh.Submeshes.Add(new SubmeshInfo(Path.GetFileNameWithoutExtension(filePath), mesh.Vertices.Count, mesh.Triangles.Count));
        return mesh;
    }

    // ------------------------------------------------------------------
    // 3. STANFORD PLY (ASCII)
    // ------------------------------------------------------------------
    private static Mesh3DData ParsePly(string filePath)
    {
        var mesh = new Mesh3DData { FormatName = "Stanford PLY" };
        using var sr = new StreamReader(filePath, Encoding.UTF8);
        int vertTarget = 0, faceTarget = 0;
        bool isAscii = true;
        string? line;
        while ((line = sr.ReadLine()) is not null)
        {
            var t = line.Trim();
            if (t.StartsWith("format ", StringComparison.OrdinalIgnoreCase))
                isAscii = t.Contains("ascii", StringComparison.OrdinalIgnoreCase);
            else if (t.StartsWith("element vertex ", StringComparison.OrdinalIgnoreCase))
                int.TryParse(t.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault(), out vertTarget);
            else if (t.StartsWith("element face ", StringComparison.OrdinalIgnoreCase))
                int.TryParse(t.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault(), out faceTarget);
            else if (t.Equals("end_header", StringComparison.OrdinalIgnoreCase))
                break;
        }

        mesh.Metadata["Encoding"] = isAscii ? "ASCII" : "Binary";
        if (!isAscii) return mesh;

        for (int i = 0; i < vertTarget && (line = sr.ReadLine()) is not null; i++)
        {
            var p = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 3 && TryD(p[0], out double x) && TryD(p[1], out double y) && TryD(p[2], out double z))
                mesh.Vertices.Add(new Vec3(x, y, z));
        }
        for (int i = 0; i < faceTarget && (line = sr.ReadLine()) is not null; i++)
        {
            var p = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 4 && int.TryParse(p[0], out int n) && p.Length >= n + 1)
            {
                var idx = new int[n];
                for (int k = 0; k < n; k++) int.TryParse(p[k + 1], out idx[k]);
                for (int k = 1; k < n - 1; k++)
                    mesh.Triangles.Add(new TriIndex(idx[0], idx[k], idx[k + 1]));
            }
        }
        return mesh;
    }

    // ------------------------------------------------------------------
    // 4. GLTF 2.0 / GLB
    // ------------------------------------------------------------------
    private static Mesh3DData ParseGltf(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var mesh = new Mesh3DData { FormatName = ext == ".glb" ? "glTF 2.0 Binary (GLB)" : "glTF 2.0 (JSON)" };
        string jsonText;
        byte[]? binChunk = null;

        if (ext == ".glb")
        {
            var bytes = File.ReadAllBytes(filePath);
            if (bytes.Length < 20 || Encoding.ASCII.GetString(bytes, 0, 4) != "glTF")
                throw new InvalidDataException("Invalid GLB header.");
            uint version = BitConverter.ToUInt32(bytes, 4);
            mesh.Metadata["glTF Version"] = version.ToString();

            int pos = 12;
            jsonText = "";
            while (pos + 8 <= bytes.Length)
            {
                int chunkLen = (int)BitConverter.ToUInt32(bytes, pos);
                uint chunkType = BitConverter.ToUInt32(bytes, pos + 4);
                pos += 8;
                if (pos + chunkLen > bytes.Length) break;
                if (chunkType == 0x4E4F534A) // JSON
                    jsonText = Encoding.UTF8.GetString(bytes, pos, chunkLen);
                else if (chunkType == 0x004E4942) // BIN
                    binChunk = bytes[pos..(pos + chunkLen)];
                pos += chunkLen;
            }
        }
        else
        {
            jsonText = File.ReadAllText(filePath, Encoding.UTF8);
        }

        if (string.IsNullOrWhiteSpace(jsonText)) return mesh;
        using var doc = JsonDocument.Parse(jsonText);
        var root = doc.RootElement;
        var baseDir = Path.GetDirectoryName(filePath) ?? "";

        // Load buffers
        var buffers = new List<byte[]>();
        if (root.TryGetProperty("buffers", out var bufsEl))
        {
            int idx = 0;
            foreach (var b in bufsEl.EnumerateArray())
            {
                if (b.TryGetProperty("uri", out var uriProp) && uriProp.GetString() is { Length: > 0 } uri)
                {
                    if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    {
                        int comma = uri.IndexOf(',');
                        buffers.Add(comma >= 0 ? Convert.FromBase64String(uri[(comma + 1)..]) : []);
                    }
                    else
                    {
                        var binPath = Path.Combine(baseDir, Uri.UnescapeDataString(uri));
                        buffers.Add(File.Exists(binPath) ? File.ReadAllBytes(binPath) : []);
                    }
                }
                else if (idx == 0 && binChunk is not null)
                {
                    buffers.Add(binChunk);
                }
                else
                {
                    buffers.Add([]);
                }
                idx++;
            }
        }

        if (root.TryGetProperty("materials", out var matsEl))
        {
            foreach (var m in matsEl.EnumerateArray())
                mesh.Materials.Add(m.TryGetProperty("name", out var nm) ? (nm.GetString() ?? "Material") : "Material");
        }
        if (root.TryGetProperty("animations", out var animsEl))
        {
            foreach (var a in animsEl.EnumerateArray())
                mesh.Animations.Add(a.TryGetProperty("name", out var nm) ? (nm.GetString() ?? "Animation") : "Animation");
        }

        var bufferViews = root.TryGetProperty("bufferViews", out var bvsEl) ? bvsEl.EnumerateArray().ToList() : [];
        var accessors = root.TryGetProperty("accessors", out var accsEl) ? accsEl.EnumerateArray().ToList() : [];

        if (root.TryGetProperty("meshes", out var meshesEl))
        {
            foreach (var mEl in meshesEl.EnumerateArray())
            {
                string mName = mEl.TryGetProperty("name", out var mn) ? (mn.GetString() ?? "Mesh") : "Mesh";
                int startVerts = mesh.Vertices.Count;
                int startTris = mesh.Triangles.Count;

                if (!mEl.TryGetProperty("primitives", out var prims)) continue;
                foreach (var prim in prims.EnumerateArray())
                {
                    int primBase = mesh.Vertices.Count;
                    if (!prim.TryGetProperty("attributes", out var attrs) || !attrs.TryGetProperty("POSITION", out var posAccEl))
                        continue;

                    var posVecs = ReadGltfVec3Accessor(posAccEl.GetInt32(), accessors, bufferViews, buffers);
                    mesh.Vertices.AddRange(posVecs);

                    if (prim.TryGetProperty("indices", out var idxAccEl))
                    {
                        var indices = ReadGltfIntAccessor(idxAccEl.GetInt32(), accessors, bufferViews, buffers);
                        for (int i = 0; i + 2 < indices.Count; i += 3)
                            mesh.Triangles.Add(new TriIndex(primBase + indices[i], primBase + indices[i + 1], primBase + indices[i + 2]));
                    }
                    else
                    {
                        for (int i = 0; i + 2 < posVecs.Count; i += 3)
                            mesh.Triangles.Add(new TriIndex(primBase + i, primBase + i + 1, primBase + i + 2));
                    }
                }
                mesh.Submeshes.Add(new SubmeshInfo(mName, mesh.Vertices.Count - startVerts, mesh.Triangles.Count - startTris));
            }
        }

        return mesh;
    }

    private static List<Vec3> ReadGltfVec3Accessor(int accIdx, List<JsonElement> accessors, List<JsonElement> bufferViews, List<byte[]> buffers)
    {
        var list = new List<Vec3>();
        if (accIdx < 0 || accIdx >= accessors.Count) return list;
        var acc = accessors[accIdx];
        int bvIdx = acc.GetProperty("bufferView").GetInt32();
        int count = acc.GetProperty("count").GetInt32();
        int accOff = acc.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0;
        var bv = bufferViews[bvIdx];
        int bufIdx = bv.GetProperty("buffer").GetInt32();
        int bvOff = bv.TryGetProperty("byteOffset", out var bo) ? bo.GetInt32() : 0;
        int stride = bv.TryGetProperty("byteStride", out var bs) ? bs.GetInt32() : 12;
        if (stride < 12) stride = 12;
        if (bufIdx < 0 || bufIdx >= buffers.Count) return list;
        var buf = buffers[bufIdx];

        int pos = bvOff + accOff;
        for (int i = 0; i < count && pos + 12 <= buf.Length; i++)
        {
            list.Add(new Vec3(
                BitConverter.ToSingle(buf, pos),
                BitConverter.ToSingle(buf, pos + 4),
                BitConverter.ToSingle(buf, pos + 8)));
            pos += stride;
        }
        return list;
    }

    private static List<int> ReadGltfIntAccessor(int accIdx, List<JsonElement> accessors, List<JsonElement> bufferViews, List<byte[]> buffers)
    {
        var list = new List<int>();
        if (accIdx < 0 || accIdx >= accessors.Count) return list;
        var acc = accessors[accIdx];
        int bvIdx = acc.GetProperty("bufferView").GetInt32();
        int count = acc.GetProperty("count").GetInt32();
        int compType = acc.GetProperty("componentType").GetInt32();
        int accOff = acc.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0;
        var bv = bufferViews[bvIdx];
        int bufIdx = bv.GetProperty("buffer").GetInt32();
        int bvOff = bv.TryGetProperty("byteOffset", out var bo) ? bo.GetInt32() : 0;
        if (bufIdx < 0 || bufIdx >= buffers.Count) return list;
        var buf = buffers[bufIdx];

        int pos = bvOff + accOff;
        int elemSize = compType == 5121 ? 1 : (compType == 5123 ? 2 : 4);
        for (int i = 0; i < count && pos + elemSize <= buf.Length; i++)
        {
            int val = compType switch
            {
                5121 => buf[pos],
                5123 => BitConverter.ToUInt16(buf, pos),
                _ => (int)BitConverter.ToUInt32(buf, pos),
            };
            list.Add(val);
            pos += elemSize;
        }
        return list;
    }

    // ------------------------------------------------------------------
    // 5. KAYDARA FBX (BINARY 6.x / 7.5+ & ASCII)
    // ------------------------------------------------------------------
    private sealed class FbxNode
    {
        public string Name { get; init; } = "";
        public List<object> Props { get; } = [];
        public List<FbxNode> Children { get; } = [];
    }

    private static Mesh3DData ParseFbx(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        bool isBinary = bytes.Length >= 27 && Encoding.ASCII.GetString(bytes, 0, 18) == "Kaydara FBX Binary";
        return isBinary ? ParseFbxBinary(filePath, bytes) : ParseFbxAscii(filePath);
    }

    private static Mesh3DData ParseFbxBinary(string filePath, byte[] data)
    {
        uint version = BitConverter.ToUInt32(data, 23);
        bool is64 = version >= 7500;
        var mesh = new Mesh3DData { FormatName = $"Kaydara FBX Binary (v{version / 1000.0:0.0})" };
        mesh.Metadata["FBX Version"] = version.ToString();

        var roots = new List<FbxNode>();
        int pos = 27;
        int nullSize = is64 ? 25 : 13;
        while (pos + nullSize <= data.Length)
        {
            var (node, nextPos) = ReadFbxBinaryNode(data, pos, is64);
            if (node is null) break;
            roots.Add(node);
            pos = nextPos;
        }

        ExtractFbxScene(roots, mesh, filePath);
        return mesh;
    }

    private static (FbxNode? Node, int NextPos) ReadFbxBinaryNode(byte[] data, int pos, bool is64)
    {
        long endOffset, numProps, propListLen;
        byte nameLen;
        if (is64)
        {
            if (pos + 25 > data.Length) return (null, data.Length);
            endOffset = (long)BitConverter.ToUInt64(data, pos);
            numProps = (long)BitConverter.ToUInt64(data, pos + 8);
            propListLen = (long)BitConverter.ToUInt64(data, pos + 16);
            nameLen = data[pos + 24];
            pos += 25;
        }
        else
        {
            if (pos + 13 > data.Length) return (null, data.Length);
            endOffset = BitConverter.ToUInt32(data, pos);
            numProps = BitConverter.ToUInt32(data, pos + 4);
            propListLen = BitConverter.ToUInt32(data, pos + 8);
            nameLen = data[pos + 12];
            pos += 13;
        }

        if (endOffset == 0 && numProps == 0 && propListLen == 0 && nameLen == 0)
            return (null, pos);
        if (pos + nameLen > data.Length || endOffset > data.Length || endOffset < pos)
            return (null, data.Length);

        var node = new FbxNode { Name = Encoding.UTF8.GetString(data, pos, nameLen) };
        pos += nameLen;
        int propsEnd = (int)Math.Min(data.Length, pos + propListLen);

        try
        {
            for (long i = 0; i < numProps && pos < propsEnd; i++)
            {
                var (val, np) = ReadFbxProperty(data, pos);
                node.Props.Add(val);
                pos = np;
            }
        }
        catch { }

        pos = propsEnd;
        int nullSize = is64 ? 25 : 13;
        while (pos + nullSize <= endOffset)
        {
            var (child, np) = ReadFbxBinaryNode(data, pos, is64);
            if (child is null) break;
            node.Children.Add(child);
            pos = np;
        }

        return (node, (int)endOffset);
    }

    private static (object Val, int NextPos) ReadFbxProperty(byte[] data, int pos)
    {
        char type = (char)data[pos++];
        switch (type)
        {
            case 'Y': return (BitConverter.ToInt16(data, pos), pos + 2);
            case 'C': return (data[pos] != 0, pos + 1);
            case 'I': return (BitConverter.ToInt32(data, pos), pos + 4);
            case 'F': return ((double)BitConverter.ToSingle(data, pos), pos + 4);
            case 'D': return (BitConverter.ToDouble(data, pos), pos + 8);
            case 'L': return (BitConverter.ToInt64(data, pos), pos + 8);
            case 'S':
            case 'R':
            {
                int len = (int)BitConverter.ToUInt32(data, pos);
                pos += 4;
                var slice = data[pos..(pos + len)];
                pos += len;
                if (type == 'R') return (slice, pos);
                int sep = Array.IndexOf(slice, (byte)0);
                var str = Encoding.UTF8.GetString(sep >= 0 ? slice[..sep] : slice);
                return (str, pos);
            }
            case 'f':
            case 'd':
            case 'i':
            case 'l':
            case 'b':
            {
                int arrLen = (int)BitConverter.ToUInt32(data, pos);
                int encoding = (int)BitConverter.ToUInt32(data, pos + 4);
                int compLen = (int)BitConverter.ToUInt32(data, pos + 8);
                pos += 12;
                byte[] buf = data[pos..(pos + compLen)];
                pos += compLen;

                if (encoding == 1)
                {
                    using var ms = new MemoryStream(buf);
                    using var zs = new ZLibStream(ms, CompressionMode.Decompress);
                    using var outMs = new MemoryStream();
                    zs.CopyTo(outMs);
                    buf = outMs.ToArray();
                }

                if (type == 'd')
                {
                    int n = Math.Min(arrLen, buf.Length / 8);
                    var arr = new double[n];
                    for (int i = 0; i < n; i++) arr[i] = BitConverter.ToDouble(buf, i * 8);
                    return (arr, pos);
                }
                if (type == 'f')
                {
                    int n = Math.Min(arrLen, buf.Length / 4);
                    var arr = new double[n];
                    for (int i = 0; i < n; i++) arr[i] = BitConverter.ToSingle(buf, i * 4);
                    return (arr, pos);
                }
                if (type == 'i')
                {
                    int n = Math.Min(arrLen, buf.Length / 4);
                    var arr = new int[n];
                    for (int i = 0; i < n; i++) arr[i] = BitConverter.ToInt32(buf, i * 4);
                    return (arr, pos);
                }
                return (Array.Empty<int>(), pos);
            }
            default:
                throw new InvalidDataException($"Unknown FBX property type '{type}'");
        }
    }

    private static Mesh3DData ParseFbxAscii(string filePath)
    {
        var mesh = new Mesh3DData { FormatName = "Kaydara FBX ASCII" };
        var text = File.ReadAllText(filePath, Encoding.UTF8);

        // Extract Vertices & PolygonVertexIndex blocks cleanly from ASCII FBX
        var vertMatches = Regex.Matches(text, @"Vertices\s*:\s*\*?\d*\s*\{\s*a:\s*([^}]+)\}", RegexOptions.Singleline);
        var idxMatches = Regex.Matches(text, @"PolygonVertexIndex\s*:\s*\*?\d*\s*\{\s*a:\s*([^}]+)\}", RegexOptions.Singleline);
        var geomNames = Regex.Matches(text, @"Geometry\s*:\s*\d+\s*,\s*""(?:Geometry::)?([^""]*)""", RegexOptions.Multiline);

        int count = Math.Min(vertMatches.Count, idxMatches.Count);
        for (int g = 0; g < count; g++)
        {
            int vBase = mesh.Vertices.Count;
            int tBase = mesh.Triangles.Count;

            var vNums = vertMatches[g].Groups[1].Value.Split([',', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i + 2 < vNums.Length; i += 3)
            {
                if (TryD(vNums[i], out double x) && TryD(vNums[i + 1], out double y) && TryD(vNums[i + 2], out double z))
                    mesh.Vertices.Add(new Vec3(x, y, z));
            }

            var iNums = idxMatches[g].Groups[1].Value.Split([',', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);
            var poly = new List<int>(4);
            foreach (var tok in iNums)
            {
                if (!int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out int raw)) continue;
                if (raw < 0)
                {
                    poly.Add((-raw) - 1);
                    for (int k = 1; k < poly.Count - 1; k++)
                        mesh.Triangles.Add(new TriIndex(vBase + poly[0], vBase + poly[k], vBase + poly[k + 1]));
                    poly.Clear();
                }
                else
                {
                    poly.Add(raw);
                }
            }

            var subName = g < geomNames.Count ? geomNames[g].Groups[1].Value : $"Geometry_{g + 1}";
            mesh.Submeshes.Add(new SubmeshInfo(subName, mesh.Vertices.Count - vBase, mesh.Triangles.Count - tBase));
        }

        foreach (Match m in Regex.Matches(text, @"Material\s*:\s*\d+\s*,\s*""(?:Material::)?([^""]+)"""))
            if (!mesh.Materials.Contains(m.Groups[1].Value)) mesh.Materials.Add(m.Groups[1].Value);

        foreach (Match m in Regex.Matches(text, @"Model\s*:\s*\d+\s*,\s*""(?:Model::)?([^""]+)""\s*,\s*""LimbNode"""))
            mesh.Bones.Add(m.Groups[1].Value);

        foreach (Match m in Regex.Matches(text, @"AnimationStack\s*:\s*\d+\s*,\s*""(?:AnimStack::)?([^""]+)"""))
            mesh.Animations.Add(m.Groups[1].Value);

        var baseDir = Path.GetDirectoryName(filePath) ?? "";
        foreach (Match m in Regex.Matches(text, @"RelativeFilename\s*:\s*""([^""]+)"""))
        {
            var rel = m.Groups[1].Value;
            var exists = File.Exists(Path.Combine(baseDir, rel)) || File.Exists(rel);
            mesh.Textures.Add(new TextureRefInfo(Path.GetFileName(rel), rel, exists));
        }

        return mesh;
    }

    private static void ExtractFbxScene(List<FbxNode> roots, Mesh3DData mesh, string filePath)
    {
        var baseDir = Path.GetDirectoryName(filePath) ?? "";
        foreach (var node in roots)
        {
            if (node.Name == "FBXHeaderExtension")
            {
                foreach (var ch in node.Children)
                {
                    if (ch.Name == "Creator" && ch.Props.Count > 0)
                        mesh.Metadata["Creator"] = ch.Props[0].ToString() ?? "";
                }
            }
            else if (node.Name == "Objects")
            {
                foreach (var obj in node.Children)
                {
                    string objName = obj.Props.Count >= 2 ? (obj.Props[1].ToString() ?? obj.Name) : obj.Name;
                    string objSub = obj.Props.Count >= 3 ? (obj.Props[2].ToString() ?? "") : "";
                    if (objName.Contains("::")) objName = objName[(objName.IndexOf("::", StringComparison.Ordinal) + 2)..];

                    if (obj.Name == "Geometry")
                    {
                        double[]? rawV = null;
                        int[]? rawI = null;
                        foreach (var ch in obj.Children)
                        {
                            if (ch.Name == "Vertices" && ch.Props.Count > 0 && ch.Props[0] is double[] dv) rawV = dv;
                            else if (ch.Name == "PolygonVertexIndex" && ch.Props.Count > 0 && ch.Props[0] is int[] iv) rawI = iv;
                            else if (ch.Name == "LayerElementUV")
                            {
                                var uvNode = ch.Children.FirstOrDefault(x => x.Name == "UV");
                                if (uvNode?.Props.FirstOrDefault() is double[] uvs) mesh.UvCount += uvs.Length / 2;
                            }
                            else if (ch.Name == "LayerElementNormal")
                            {
                                var nNode = ch.Children.FirstOrDefault(x => x.Name == "Normals");
                                if (nNode?.Props.FirstOrDefault() is double[] ns) mesh.NormalCount += ns.Length / 3;
                            }
                        }

                        if (rawV is not null && rawI is not null)
                        {
                            int vBase = mesh.Vertices.Count;
                            int tBase = mesh.Triangles.Count;
                            for (int i = 0; i + 2 < rawV.Length; i += 3)
                                mesh.Vertices.Add(new Vec3(rawV[i], rawV[i + 1], rawV[i + 2]));

                            var poly = new List<int>(4);
                            foreach (int raw in rawI)
                            {
                                if (raw < 0)
                                {
                                    poly.Add((-raw) - 1);
                                    for (int k = 1; k < poly.Count - 1; k++)
                                        mesh.Triangles.Add(new TriIndex(vBase + poly[0], vBase + poly[k], vBase + poly[k + 1]));
                                    poly.Clear();
                                }
                                else
                                {
                                    poly.Add(raw);
                                }
                            }
                            mesh.Submeshes.Add(new SubmeshInfo(string.IsNullOrWhiteSpace(objName) ? "Geometry" : objName, mesh.Vertices.Count - vBase, mesh.Triangles.Count - tBase));
                        }
                    }
                    else if (obj.Name == "Model" && objSub is "LimbNode" or "Limb")
                    {
                        mesh.Bones.Add(objName);
                    }
                    else if (obj.Name == "Material")
                    {
                        mesh.Materials.Add(objName);
                    }
                    else if (obj.Name == "AnimationStack")
                    {
                        mesh.Animations.Add(objName);
                    }
                    else if (obj.Name == "Texture")
                    {
                        var relNode = obj.Children.FirstOrDefault(c => c.Name is "RelativeFilename" or "FileName");
                        if (relNode?.Props.FirstOrDefault() is string fn && !string.IsNullOrWhiteSpace(fn))
                        {
                            bool exists = File.Exists(Path.Combine(baseDir, fn)) || File.Exists(fn);
                            mesh.Textures.Add(new TextureRefInfo(objName, fn, exists));
                        }
                    }
                }
            }
        }
    }

    private static bool TryD(string s, out double val) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val);
}
