using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GoatieCore
{
    /// <summary>OBJ model loading and a lit material that works in HIGH HORNS' build. Public so other mods can use it.</summary>
    public static class ObjMesh
    {
        /// <summary>
        /// OBJ (v/vt/vn, polygons fanned into triangles). OBJ is right-handed: X and winding are flipped for Unity.
        /// Pivot at the feet or the bounds centre. Throws on bad data or more than maxTris triangles.
        /// </summary>
        public static Mesh Parse(IEnumerable<string> lines, string name, float scale, bool feetPivot, int maxTris)
        {
            var ci = CultureInfo.InvariantCulture;
            var pos = new List<Vector3>(); var uv = new List<Vector2>(); var nrm = new List<Vector3>();
            var outV = new List<Vector3>(); var outUv = new List<Vector2>(); var outN = new List<Vector3>();
            var tris = new List<int>();
            var map = new Dictionary<string, int>();
            foreach (var raw in lines)
            {
                var l = raw.Trim();
                if (l.Length < 2) continue;
                var p = l.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
                switch (p[0])
                {
                    case "v": pos.Add(new Vector3(-float.Parse(p[1], ci), float.Parse(p[2], ci), float.Parse(p[3], ci))); break;
                    case "vt": uv.Add(new Vector2(float.Parse(p[1], ci), float.Parse(p[2], ci))); break;
                    case "vn": nrm.Add(new Vector3(-float.Parse(p[1], ci), float.Parse(p[2], ci), float.Parse(p[3], ci))); break;
                    case "f":
                        var face = new List<int>();
                        for (int i = 1; i < p.Length; i++)
                        {
                            if (!map.TryGetValue(p[i], out int idx))
                            {
                                var s = p[i].Split('/');
                                idx = outV.Count;
                                outV.Add(pos[Index(s[0], pos.Count)]);
                                outUv.Add(s.Length > 1 && s[1] != "" ? uv[Index(s[1], uv.Count)] : Vector2.zero);
                                outN.Add(s.Length > 2 && s[2] != "" ? nrm[Index(s[2], nrm.Count)] : Vector3.up);
                                map[p[i]] = idx;
                            }
                            face.Add(idx);
                        }
                        for (int i = 1; i + 1 < face.Count; i++) { tris.Add(face[0]); tris.Add(face[i + 1]); tris.Add(face[i]); }
                        if (tris.Count / 3 > maxTris) throw new System.InvalidOperationException($"model has more than {maxTris} triangles");
                        break;
                }
            }
            if (outV.Count == 0 || tris.Count == 0) throw new System.InvalidOperationException("model has no faces");
            var b = new Bounds(outV[0], Vector3.zero);
            foreach (var v in outV) b.Encapsulate(v);
            var offset = feetPivot ? new Vector3(b.center.x, b.min.y, b.center.z) : b.center;
            for (int i = 0; i < outV.Count; i++) outV[i] = (outV[i] - offset) * scale;
            var m = new Mesh { name = name };
            if (outV.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(outV); m.SetUVs(0, outUv); m.SetNormals(outN); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        // OBJ indices are 1-based; negative ones count back from the end.
        static int Index(string s, int count)
        {
            int i = int.Parse(s, CultureInfo.InvariantCulture);
            int r = i < 0 ? count + i : i - 1;
            if (r < 0 || r >= count) throw new System.InvalidOperationException("model has a face pointing at a missing vertex");
            return r;
        }

        public static Material MakeMaterial(Texture2D tex)
        {
            var mat = new Material(FindLitShader());
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            return mat;
        }

        static Shader lit;

        // Shaders the build doesn't use get stripped, so fall back to one a scene renderer is using.
        public static Shader FindLitShader()
        {
            if (lit) return lit;
            foreach (var n in new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Standard" })
            {
                var s = Shader.Find(n);
                if (s && s.isSupported) return lit = s;
            }
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m && m.shader && m.shader.name.Contains("Lit") && (m.HasProperty("_BaseMap") || m.HasProperty("_MainTex")))
                    return lit = m.shader;
            }
            return Shader.Find("Unlit/Texture") ?? Shader.Find("Hidden/InternalErrorShader");
        }
    }
}
