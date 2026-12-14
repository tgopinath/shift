using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shift.Tests
{
    /// <summary>
    /// Render budget for the Night Bazaar (brief §15). From the busiest viewpoints, counts what the
    /// camera would submit: visible renderers (frustum and range), their triangles and draw submissions
    /// (one per sub-mesh, before any batching, so a safe upper bound). Budget: 150k triangles and
    /// 400 submissions before batching. On-device profiling is still required before release.
    /// </summary>
    public class PerformanceBudgetTests
    {
        public const int TriangleBudget = 150_000;
        public const int SubmissionBudget = 400;

        private static readonly (string name, Vector3 pos, Vector3 euler)[] Views =
        {
            ("street_south", new Vector3(0f, 2.8f, -20f), new Vector3(10f, 0f, 0f)),
            ("street_north", new Vector3(0f, 2.8f, 18f), new Vector3(10f, 180f, 0f)),
            ("overview", new Vector3(0f, 18f, -26f), new Vector3(35f, 0f, 0f)),
            ("alley", new Vector3(-10f, 2f, 0.5f), new Vector3(8f, 90f, 0f)),
        };

        [UnityTest]
        public IEnumerator NightBazaar_StaysWithinRenderBudget()
        {
            yield return SceneManager.LoadSceneAsync("NightBazaar", LoadSceneMode.Single);
            for (int i = 0; i < 5; i++) yield return null;
            var cam = Camera.main;
            var follow = cam.GetComponent<Shift.Movement.ThirdPersonCamera>();
            if (follow != null) follow.enabled = false;
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);

            var report = new System.Text.StringBuilder("view,visible_renderers,triangles,submissions\n");
            int worstTris = 0, worstSubs = 0;
            foreach (var v in Views)
            {
                cam.transform.SetPositionAndRotation(v.pos, Quaternion.Euler(v.euler));
                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                int visible = 0, tris = 0, subs = 0;
                foreach (var r in renderers)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    Mesh mesh = mf != null ? mf.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
                    if (mesh == null) continue; // particles, lines
                    visible++;
                    for (int s = 0; s < mesh.subMeshCount; s++) tris += (int)(mesh.GetIndexCount(s) / 3);
                    subs += mesh.subMeshCount * (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off ? 2 : 1); // + shadow pass
                }
                report.Append($"{v.name},{visible},{tris},{subs}\n");
                worstTris = Mathf.Max(worstTris, tris);
                worstSubs = Mathf.Max(worstSubs, subs);
                yield return null;
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "Logs", "render-budget.csv"), report.ToString());
            Debug.Log("[SHIFT] Render budget\n" + report);
            Assert.Greater(worstTris, 0, "Something was visible");
            Assert.LessOrEqual(worstTris, TriangleBudget, "Triangle budget");
            Assert.LessOrEqual(worstSubs, SubmissionBudget, "Draw submissions before batching");
        }
    }
}
