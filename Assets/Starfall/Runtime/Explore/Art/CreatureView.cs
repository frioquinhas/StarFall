// What a species looks like and how it moves on screen. Bodies are assembled from the species' traits
// (plan, size, neck, tail, horns, colours); legs swing with speed, wings flap, serpents undulate.
// Clients interpolate the server's snapshots; nothing here affects gameplay.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class CreatureView : MonoBehaviour
    {
        public ulong Id; public Species S; public Body Body; public float Hp01 = 1; public CreatureAct Act;
        public float LastSeen; public bool Dead; public ulong CarcassId; public bool Looted;
        Vector3 targetLocal, targetFwd; bool snapped;
        Transform model, head, tail; readonly List<Transform> legs = new(); readonly List<Transform> wings = new(); readonly List<Transform> segs = new();
        float phase, hurtFlash, deathT; Vector3 lastLocal; float speed; Transform glint;

        public Vector3 CentreWorld => transform.position + transform.up * (S.Plan == BodyPlan.Serpente ? S.Size * .25f : S.Size * .55f);
        public float HitRadius => S.Plan == BodyPlan.Humanoide ? .5f : S.Boss ? S.Size * .45f : Mathf.Max(.45f, S.Size * .5f);

        public static CreatureView Build(Body body, Species s, ulong id)
        {
            var go = new GameObject(s.Name); go.transform.SetParent(body.T, false);
            var v = go.AddComponent<CreatureView>(); v.Id = id; v.S = s; v.Body = body;
            v.model = new GameObject("Modelo").transform; v.model.SetParent(go.transform, false);
            var art = ExploreArt.Prefab("Criatura" + s.Plan);
            if (art) { var inst = Instantiate(art, v.model); inst.transform.localScale = Vector3.one * s.Size; }
            else v.Assemble();
            return v;
        }

        void Assemble()
        {
            var r = new Rng(S.LookSeed);
            var skin = S.Plan == BodyPlan.Humanoide ? ExploreArt.Plain(S.Skin, .35f) : ExploreArt.Hide(S.Skin, S.Glow * .5f + S.Belly * .5f, (int)(S.LookSeed % 3));
            var belly = ExploreArt.Plain(S.Belly, .3f);
            var glow = ExploreArt.Glowing(S.Glow * .6f, S.Glow, S.Boss ? 2.2f : 1.4f);
            var horn = ExploreArt.Bone();
            float sz = S.Size, bulk = S.Bulk;
            var sph = ExploreArt.Sphere(); var cyl = ExploreArt.Cyl(); var cone = ExploreArt.Crystal();
            Transform P(Transform parent, Mesh m, Material mat, Vector3 pos, Vector3 scl, Quaternion? rot = null) => ExploreArt.Part(parent, m, mat, pos, rot ?? Quaternion.identity, scl);
            Transform Pivot(Transform parent, Vector3 pos) { var t = new GameObject("pivô").transform; t.SetParent(parent, false); t.localPosition = pos; return t; }

            switch (S.Plan)
            {
                case BodyPlan.Serpente:
                {
                    int n = 12; float seg = sz * .32f;
                    for (int i = 0; i < n; i++)
                    {
                        var t = Pivot(model, new Vector3(0, seg * .45f, -i * seg * .8f));
                        float k = 1 - i / (float)n * .7f;
                        P(t, sph, i % 2 == 0 ? skin : belly, Vector3.zero, new Vector3(seg * k * bulk, seg * .85f * k, seg * 1.2f));
                        if (i % 3 == 1) P(t, sph, glow, new Vector3(0, seg * .4f * k, 0), Vector3.one * seg * .25f * k);
                        segs.Add(t);
                    }
                    head = Pivot(model, new Vector3(0, seg * .55f, seg * .7f));
                    P(head, sph, skin, Vector3.zero, new Vector3(seg * 1.1f, seg * .8f, seg * 1.5f));
                    P(head, sph, glow, new Vector3(-seg * .3f, seg * .2f, seg * .5f), Vector3.one * seg * .18f);
                    P(head, sph, glow, new Vector3(seg * .3f, seg * .2f, seg * .5f), Vector3.one * seg * .18f);
                    if (S.Horns > 0) for (int i = -1; i <= 1; i += 2) P(head, cone, horn, new Vector3(i * seg * .3f, seg * .5f, -seg * .2f), new Vector3(seg * .2f, seg * S.Horns * 2, seg * .2f), Quaternion.Euler(-40, 0, i * 20));
                    break;
                }
                case BodyPlan.Humanoide:
                {
                    // a lanky scavenger: long legs, hunched shoulders, crested skull, goggles that glow, a patched coat
                    float hgt = sz, leg = hgt * .47f; var coat = belly; var dark = ExploreArt.Plain(new Color(.08f, .07f, .07f), .4f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var hip = Pivot(model, new Vector3(side * hgt * .07f, leg, 0));
                        P(hip, cyl, coat, new Vector3(0, -leg * .28f, 0), new Vector3(hgt * .075f, leg * .56f, hgt * .075f));
                        var knee = Pivot(hip, new Vector3(0, -leg * .55f, 0)); knee.localRotation = Quaternion.Euler(-12, 0, 0);
                        P(knee, cyl, skin, new Vector3(0, -leg * .22f, 0), new Vector3(hgt * .05f, leg * .45f, hgt * .05f));
                        P(knee, sph, dark, new Vector3(0, -leg * .45f, hgt * .04f), new Vector3(hgt * .08f, hgt * .05f, hgt * .14f));
                        legs.Add(hip);
                    }
                    var torso = Pivot(model, new Vector3(0, leg, 0)); torso.localRotation = Quaternion.Euler(12, 0, 0);
                    P(torso, cyl, coat, new Vector3(0, hgt * .17f, 0), new Vector3(hgt * .21f * bulk, hgt * .36f, hgt * .15f));
                    P(torso, sph, dark, new Vector3(0, hgt * .02f, 0), new Vector3(hgt * .22f * bulk, hgt * .06f, hgt * .16f));          // belt
                    P(torso, sph, coat, new Vector3(0, hgt * .34f, -hgt * .02f), new Vector3(hgt * .3f * bulk, hgt * .1f, hgt * .17f));  // shoulders
                    head = Pivot(torso, new Vector3(0, hgt * .43f, hgt * .04f));
                    P(head, sph, skin, new Vector3(0, hgt * .05f, 0), new Vector3(hgt * .12f, hgt * .15f, hgt * .14f));
                    P(head, sph, skin, new Vector3(0, hgt * .02f, hgt * .06f), new Vector3(hgt * .09f, hgt * .07f, hgt * .1f));         // snout
                    for (int i = -1; i <= 1; i += 2) P(head, sph, glow, new Vector3(i * hgt * .035f, hgt * .07f, hgt * .065f), Vector3.one * hgt * .035f);
                    P(head, cone, horn, new Vector3(0, hgt * .13f, -hgt * .02f), new Vector3(hgt * .03f, hgt * (.12f + S.Horns * .3f), hgt * .1f), Quaternion.Euler(-30, 0, 0));   // crest
                    var gunMat = ExploreArt.Metal(new Color(.4f, .38f, .36f), .5f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var sh = Pivot(torso, new Vector3(side * hgt * .16f * bulk, hgt * .33f, 0));
                        sh.localRotation = side > 0 ? Quaternion.Euler(-70, 0, 0) : Quaternion.Euler(-50, 25, 0);   // both hands on the gun
                        P(sh, cyl, coat, new Vector3(0, -hgt * .14f, 0), new Vector3(hgt * .06f, hgt * .28f, hgt * .06f));
                        P(sh, sph, skin, new Vector3(0, -hgt * .3f, 0), Vector3.one * hgt * .05f);
                        if (side > 0)
                        {
                            var g = Pivot(sh, new Vector3(0, -hgt * .31f, 0)); g.localRotation = Quaternion.Euler(70, 0, 0);
                            P(g, ExploreArt.Box(), gunMat, new Vector3(0, 0, hgt * .1f), new Vector3(hgt * .035f, hgt * .05f, hgt * .26f));
                            P(g, sph, glow, new Vector3(0, hgt * .03f, hgt * .05f), Vector3.one * hgt * .03f);
                        }
                    }
                    break;
                }
                case BodyPlan.Voador:
                {
                    var body = Pivot(model, new Vector3(0, 0, 0));
                    P(body, sph, skin, Vector3.zero, new Vector3(sz * .45f * bulk, sz * .4f, sz * 1.1f));
                    P(body, sph, belly, new Vector3(0, -sz * .1f, 0), new Vector3(sz * .38f, sz * .3f, sz * .9f));
                    head = Pivot(body, new Vector3(0, sz * .05f, sz * .6f));
                    P(head, sph, skin, Vector3.zero, Vector3.one * sz * S.Head);
                    P(head, cone, horn, new Vector3(0, 0, sz * S.Head * .7f), new Vector3(sz * .08f, sz * .45f, sz * .08f), Quaternion.Euler(90, 0, 0));   // beak
                    var wingMat = ExploreArt.Cloth(Color.Lerp(S.Skin, S.Glow, .25f));
                    for (int i = -1; i <= 1; i += 2)
                    {
                        var w = Pivot(body, new Vector3(i * sz * .2f, sz * .1f, sz * .1f));
                        P(w, ExploreArt.Sail(), wingMat, new Vector3(i * sz * .9f, 0, 0), new Vector3(sz * 1.8f, sz * .9f, 1), Quaternion.Euler(90, 0, 0));
                        P(w, sph, glow, new Vector3(i * sz * 1.5f, 0, sz * .1f), Vector3.one * sz * .1f);
                        wings.Add(w);
                    }
                    tail = Pivot(body, new Vector3(0, 0, -sz * .55f));
                    for (int i = 0; i < 4; i++) P(tail, sph, i == 3 ? glow : skin, new Vector3(0, 0, -i * sz * .25f), Vector3.one * sz * (.22f - i * .04f));
                    break;
                }
                default:
                {
                    // quadruped, hexapod or colossus
                    bool hex = S.Plan == BodyPlan.Hexapode;
                    float len = sz * (hex ? 1.5f : 1.2f), hgt = sz * (hex ? .5f : .75f), wid = sz * .55f * bulk;
                    float legLen = hex ? sz * .5f : sz * .55f;
                    var body = Pivot(model, new Vector3(0, legLen + hgt * .3f, 0));
                    P(body, sph, skin, Vector3.zero, new Vector3(wid, hgt, len));
                    P(body, sph, belly, new Vector3(0, -hgt * .18f, 0), new Vector3(wid * .85f, hgt * .7f, len * .9f));
                    int spines = r.Int(3, 7);
                    for (int i = 0; i < spines; i++) P(body, S.Boss ? cone : sph, i % 2 == 0 ? glow : horn, new Vector3(0, hgt * .45f, len * (.35f - i * .7f / spines)), S.Boss ? new Vector3(sz * .12f, sz * .5f, sz * .12f) : Vector3.one * sz * .1f);
                    // neck and head
                    var neck = Pivot(body, new Vector3(0, hgt * .15f, len * .45f));
                    float nl = sz * S.Neck;
                    P(neck, cyl, skin, new Vector3(0, nl * .35f, nl * .35f), new Vector3(wid * .45f, nl, wid * .45f), Quaternion.Euler(45, 0, 0));
                    head = Pivot(neck, new Vector3(0, nl * .7f, nl * .7f));
                    float hs = sz * S.Head * (S.Boss ? 1.3f : 1f);
                    P(head, sph, skin, Vector3.zero, new Vector3(hs * 1.1f, hs, hs * 1.5f));
                    P(head, sph, belly, new Vector3(0, -hs * .35f, hs * .3f), new Vector3(hs * .9f, hs * .4f, hs * 1.2f));   // jaw
                    for (int i = -1; i <= 1; i += 2) P(head, sph, glow, new Vector3(i * hs * .35f, hs * .15f, hs * .55f), Vector3.one * hs * .2f);
                    if (S.Horns > 0) for (int i = -1; i <= 1; i += 2) P(head, cone, horn, new Vector3(i * hs * .35f, hs * .45f, -hs * .1f), new Vector3(hs * .25f, sz * S.Horns, hs * .25f), Quaternion.Euler(-35, 0, i * 25));
                    if (hex) for (int i = -1; i <= 1; i += 2) P(head, cone, horn, new Vector3(i * hs * .3f, -hs * .2f, hs * .8f), new Vector3(hs * .15f, hs * .9f, hs * .15f), Quaternion.Euler(80, i * -25, 0));   // mandibles
                    // tail
                    tail = Pivot(body, new Vector3(0, hgt * .1f, -len * .45f));
                    float tl = sz * S.Tail;
                    for (int i = 0; i < 5; i++) P(tail, sph, skin, new Vector3(0, -i * tl * .04f, -i * tl * .22f), Vector3.one * wid * (.4f - i * .06f));
                    // legs
                    int pairs = hex ? 3 : 2;
                    for (int p = 0; p < pairs; p++)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float z = pairs == 2 ? (p == 0 ? len * .3f : -len * .3f) : len * (.32f - p * .32f);
                            var hip = Pivot(model, new Vector3(side * wid * (hex ? .55f : .38f), legLen + hgt * .1f, z));
                            float lr = sz * (hex ? .07f : .12f) * (S.Boss ? 1.4f : 1f);
                            var thighRot = hex ? Quaternion.Euler(0, 0, side * -55) : Quaternion.identity;
                            var upper = Pivot(hip, Vector3.zero); upper.localRotation = thighRot;
                            P(upper, cyl, skin, new Vector3(0, -legLen * .3f, 0), new Vector3(lr * 1.3f, legLen * .6f, lr * 1.3f));
                            var knee = Pivot(upper, new Vector3(0, -legLen * .6f, 0));
                            if (hex) knee.localRotation = Quaternion.Euler(0, 0, side * 85);
                            P(knee, cyl, belly, new Vector3(0, -legLen * .3f, 0), new Vector3(lr, legLen * .6f, lr));
                            P(knee, sph, horn, new Vector3(0, -legLen * .6f, lr * .5f), new Vector3(lr * 1.8f, lr * 1.2f, lr * 2.4f));
                            legs.Add(hip);
                        }
                    break;
                }
            }
        }

        public void Snap(Vector3 local, Vector3 fwd, float hp01, CreatureAct act)
        {
            if (hp01 < Hp01 - .001f) hurtFlash = 1;
            targetLocal = local; targetFwd = fwd; Hp01 = hp01; Act = act; LastSeen = Time.time;
            if (!snapped) { snapped = true; transform.localPosition = local; lastLocal = local; Orient(fwd, 1); }
        }

        void Orient(Vector3 fwd, float k)
        {
            var up = transform.localPosition.normalized;
            var f = Vector3.ProjectOnPlane(fwd, up); if (f.sqrMagnitude < 1e-5f) return;
            var want = Quaternion.LookRotation(f.normalized, up);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, want, k);
        }

        public void Die(ulong carcass)
        {
            Dead = true; CarcassId = carcass; deathT = 0; Act = CreatureAct.Dead;
            glint = ExploreArt.Glint(transform, Vector3.up * (S.Size * .9f + .6f), new Color(1f, .9f, .6f), .6f);
        }

        public void MarkLooted() { Looted = true; if (glint) glint.gameObject.SetActive(false); }

        void Update()
        {
            float dt = Time.deltaTime;
            if (Dead)
            {
                deathT = Mathf.Min(1, deathT + dt * 2);
                model.localRotation = Quaternion.Euler(0, 0, 90 * Mathf.SmoothStep(0, 1, deathT));
                model.localPosition = new Vector3(S.Size * .3f * deathT, S.Plan == BodyPlan.Voador ? -S.FlyHeight * deathT : 0, 0);
                if (S.Plan == BodyPlan.Voador) transform.localPosition = Vector3.Lerp(transform.localPosition, SurfaceQuery.Ground(Body, transform.localPosition), dt * 3);
                return;
            }
            float k = 1 - Mathf.Exp(-dt * 10);
            transform.localPosition = Vector3.Lerp(transform.localPosition, targetLocal, k);
            Orient(targetFwd, 1 - Mathf.Exp(-dt * 8));
            speed = Mathf.Lerp(speed, (transform.localPosition - lastLocal).magnitude / Mathf.Max(dt, 1e-4f), 1 - Mathf.Exp(-dt * 6)); lastLocal = transform.localPosition;
            phase += dt * (2f + speed * 1.6f / Mathf.Max(.5f, S.Size));
            Animate(dt);
        }

        void Animate(float dt)
        {
            float gait = Mathf.Clamp01(speed / Mathf.Max(1, S.Speed * .4f));
            for (int i = 0; i < legs.Count; i++)
            {
                float off = (i % 2 == 0 ? 0 : Mathf.PI) + (i / 2) * Mathf.PI * .5f;
                legs[i].localRotation = Quaternion.Euler(Mathf.Sin(phase * 2 + off) * 32 * gait, 0, 0);
            }
            for (int i = 0; i < wings.Count; i++) { float side = i == 0 ? -1 : 1; wings[i].localRotation = Quaternion.Euler(0, 0, side * (Mathf.Sin(phase * 3) * 38 + 8)); }
            for (int i = 0; i < segs.Count; i++) { var p = segs[i].localPosition; segs[i].localPosition = new Vector3(Mathf.Sin(phase * 1.6f - i * .6f) * S.Size * .18f * (.4f + gait), p.y, p.z); }
            if (tail) tail.localRotation = Quaternion.Euler(Mathf.Sin(phase * .9f) * 6, Mathf.Sin(phase * 1.3f) * 18, 0);
            if (head)
            {
                float lunge = Act == CreatureAct.Attack ? Mathf.Max(0, Mathf.Sin(Time.time * 9)) : 0;
                head.localRotation = Quaternion.Euler(-lunge * 25 + Mathf.Sin(phase * .7f) * 4, Mathf.Sin(phase * .37f) * 10 * (1 - gait), 0);
            }
            hurtFlash = Mathf.Max(0, hurtFlash - dt * 4);
            float pulse = 1 + hurtFlash * .08f;
            model.localScale = new Vector3(pulse, 1f / pulse, pulse);
            model.localPosition = new Vector3(0, Act == CreatureAct.Idle ? Mathf.Sin(phase * .8f) * S.Size * .01f : Mathf.Abs(Mathf.Sin(phase * 2)) * S.Size * .03f * gait, 0);
        }
    }
}
