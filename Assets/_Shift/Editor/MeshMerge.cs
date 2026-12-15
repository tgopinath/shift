using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shift.Editor
{
    /// <summary>
    /// Merges the many primitive parts of generated objects into one mesh per material (brief §15:
    /// fewer draw calls on mobile). Colliders stay on their own objects; only rendering is merged.
    /// Merged meshes are saved as assets so prefabs and scenes can reference them.
    /// </summary>
    public static class MeshMerge
    {
        public const string MeshDir = ShiftProjectSetup.Root + "/Art/Meshes/Generated";

        /// <summary>Merges every MeshRenderer under <paramref name="root"/> (except those under excluded children).</summary>
        public static int Merge(GameObject root, string assetName, ShadowCastingMode shadows = ShadowCastingMode.On, params Transform[] exclude)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var toStrip = new List<MeshRenderer>();
            var world = root.transform.worldToLocalMatrix;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (IsExcluded(r.transform, exclude)) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || r.sharedMaterial == null) continue;
                if (!groups.TryGetValue(r.sharedMaterial, out var list)) groups[r.sharedMaterial] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = 0, transform = world * r.transform.localToWorldMatrix });
                toStrip.Add(r);
            }
            if (toStrip.Count <= 1) return toStrip.Count;

            System.IO.Directory.CreateDirectory(MeshDir);
            int index = 0;
            foreach (var kv in groups)
            {
                var mesh = new Mesh { name = $"{assetName}_{kv.Key.name}" };
                int verts = 0;
                foreach (var c in kv.Value) verts += c.mesh.vertexCount;
                if (verts > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                if (root.isStatic) Unwrapping.GenerateSecondaryUVSet(mesh); // non-overlapping lightmap UVs
                string path = $"{MeshDir}/{assetName}_{index++}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);

                var go = new GameObject("Merged_" + kv.Key.name);
                go.transform.SetParent(root.transform, false);
                go.layer = root.layer;
                go.isStatic = root.isStatic;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = shadows;
            }

            foreach (var r in toStrip)
            {
                var go = r.gameObject;
                var mf = go.GetComponent<MeshFilter>();
                Object.DestroyImmediate(r);
                if (mf != null) Object.DestroyImmediate(mf);
                // Parts with no collider and no children are now empty: remove them.
                if (go.GetComponent<Collider>() == null && go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1)
                    Object.DestroyImmediate(go);
            }
            return groups.Count;
        }

        private static bool IsExcluded(Transform t, Transform[] exclude)
        {
            foreach (var e in exclude) if (e != null && (t == e || t.IsChildOf(e))) return true;
            return false;
        }
    }
}
