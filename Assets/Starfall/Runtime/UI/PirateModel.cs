// An original pirate figure built from simple shapes: boots, breeches, long coat with brass buttons,
// sash, head, and a tricorn hat. Limbs are pivots so a simple walk cycle can swing them.
using Starfall.Gen;
using UnityEngine;

namespace Starfall.UI
{
    public sealed class PirateModel : MonoBehaviour
    {
        Transform legL, legR, armL, armR, body;
        float phase;

        public static PirateModel Build(Transform parent, Color coat)
        {
            var root = new GameObject("Pirata (modelo)"); root.transform.SetParent(parent, false);
            var pm = root.AddComponent<PirateModel>();
            var skin = Mats.Lit(new Color(.86f, .66f, .52f), .35f);
            var cloth = Mats.Lit(coat, .25f);
            var dark = Mats.Lit(new Color(.12f, .08f, .06f), .45f);
            var breeches = Mats.Lit(new Color(.78f, .7f, .55f), .2f);
            var brass = Mats.Lit(new Color(.85f, .6f, .25f), .75f, 1);
            var sash = Mats.Lit(new Color(.7f, .15f, .12f), .3f);

            pm.body = new GameObject("Corpo").transform; pm.body.SetParent(root.transform, false);
            Transform Part(Transform p, Mesh m, Material mat, Vector3 pos, Vector3 rot = default, Vector3? scale = null)
            {
                var go = new GameObject("p"); go.transform.SetParent(p, false); go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(rot); go.transform.localScale = scale ?? Vector3.one;
                go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterial = mat; return go.transform;
            }
            Transform Pivot(Transform p, Vector3 pos) { var t = new GameObject("pivô").transform; t.SetParent(p, false); t.localPosition = pos; return t; }

            var limb = MeshGen.Cylinder(.07f, .08f, .5f, 10);
            pm.legL = Pivot(pm.body, new Vector3(-.12f, .95f, 0)); pm.legR = Pivot(pm.body, new Vector3(.12f, .95f, 0));
            foreach (var leg in new[] { pm.legL, pm.legR })
            {
                Part(leg, limb, breeches, new Vector3(0, -.25f, 0));
                Part(leg, MeshGen.Cylinder(.085f, .09f, .42f, 10), dark, new Vector3(0, -.72f, 0));          // boot
                Part(leg, MeshGen.Box(new Vector3(.16f, .08f, .28f)), dark, new Vector3(0, -.91f, .05f));   // toe
            }
            Part(pm.body, MeshGen.Cylinder(.2f, .3f, .85f, 14), cloth, new Vector3(0, 1.1f, 0));                // coat
            Part(pm.body, MeshGen.Cylinder(.22f, .24f, .12f, 14), sash, new Vector3(0, 1.0f, 0));               // sash
            for (int i = 0; i < 3; i++) Part(pm.body, MeshGen.Sphere(.025f, 6, 4), brass, new Vector3(0, 1.15f + i * .12f, .215f - i * .012f));
            Part(pm.body, MeshGen.Cylinder(.06f, .07f, .12f, 8), skin, new Vector3(0, 1.58f, 0));               // neck
            Part(pm.body, MeshGen.Sphere(.13f, 16, 12), skin, new Vector3(0, 1.7f, 0));                          // head
            Part(pm.body, MeshGen.Cylinder(.3f, .3f, .03f, 3), dark, new Vector3(0, 1.8f, 0), new Vector3(0, 180, 0)); // tricorn brim
            Part(pm.body, MeshGen.Cylinder(.12f, .15f, .14f, 12), dark, new Vector3(0, 1.86f, 0));               // crown
            Part(pm.body, MeshGen.Box(new Vector3(.03f, .025f, .2f)), brass, new Vector3(0, 1.82f, .27f));     // hat trim
            pm.armL = Pivot(pm.body, new Vector3(-.28f, 1.46f, 0)); pm.armR = Pivot(pm.body, new Vector3(.28f, 1.46f, 0));
            foreach (var arm in new[] { pm.armL, pm.armR })
            {
                Part(arm, MeshGen.Cylinder(.06f, .075f, .55f, 10), cloth, new Vector3(0, -.28f, 0));
                Part(arm, MeshGen.Sphere(.055f, 8, 6), skin, new Vector3(0, -.6f, 0));
            }
            return pm;
        }

        // speed in m/s along the ground; airborne poses the limbs
        public void Animate(float speed, bool airborne, float dt)
        {
            if (airborne) { Swing(25, -40); return; }
            phase += dt * Mathf.Clamp(speed, 0, 9) * 2.2f;
            float a = Mathf.Sin(phase) * Mathf.Clamp01(speed / 3f) * 35;
            Swing(a, -a * .8f);
            body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Cos(phase)) * .04f * Mathf.Clamp01(speed / 3f), 0);
        }
        void Swing(float legs, float arms)
        {
            legL.localRotation = Quaternion.Euler(legs, 0, 0); legR.localRotation = Quaternion.Euler(-legs, 0, 0);
            armL.localRotation = Quaternion.Euler(arms, 0, 4); armR.localRotation = Quaternion.Euler(-arms, 0, -4);
        }
    }
}
