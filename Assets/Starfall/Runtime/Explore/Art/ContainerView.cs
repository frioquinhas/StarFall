// Lootable containers: tin crates, banded chests, ancient urns, sealed safes, treasure chests that must be
// dug up, and carcasses. Unopened ones sparkle in their rarity colour so they can be found at dusk.
using Starfall.Core;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class ContainerView : MonoBehaviour
    {
        public ulong Id; public ContainerKind Kind; public int Tier; public bool Dig; public bool Opened; public ushort Yield;
        public string Label => Kind == ContainerKind.Veio && ItemDb.Get(Yield) != null ? "Veio de " + ItemDb.Get(Yield).Name.ToLowerInvariant() : LootGen.Label(Kind);
        Transform lid, glint; Light light; float openT; bool buried; Vector3 restLocal, lidPos;

        public static Color TierColor(int tier) => tier switch { 1 => new Color(1f, .92f, .7f), 2 => new Color(.5f, 1f, .6f), 3 => new Color(.55f, .75f, 1f), _ => new Color(1f, .7f, .25f) };

        public static ContainerView Build(Transform parent, Vector3 local, Quaternion rot, ContainerSpot spot, Material stone)
        {
            var go = new GameObject(LootGen.Label(spot.Kind)); go.transform.SetParent(parent, false); go.transform.SetLocalPositionAndRotation(local, rot);
            var v = go.AddComponent<ContainerView>(); v.Id = spot.Id; v.Kind = spot.Kind; v.Tier = spot.Tier; v.Dig = spot.Dig; v.Yield = spot.Yield;
            var t = go.transform; var r = new Rng((uint)spot.Id);
            var wood = ExploreArt.Wood(); var brass = ExploreArt.Brass();
            var art = ExploreArt.Prefab("Contentor" + spot.Kind);
            if (art) { var inst = Instantiate(art, t); v.lid = inst.transform.Find("Tampa"); }
            else switch (spot.Kind)
            {
                case ContainerKind.Caixote:
                {
                    var tin = ExploreArt.Metal(Color.HSVToRGB(r.Range(.05f, .6f), .35f, .5f), .35f);
                    ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(0, .4f, 0), Quaternion.identity, new Vector3(1.1f, .8f, .8f));
                    for (int i = -1; i <= 1; i += 2) ExploreArt.Part(t, ExploreArt.Box(), brass, new Vector3(i * .5f, .4f, 0), Quaternion.identity, new Vector3(.08f, .82f, .82f));
                    v.lid = ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(0, .82f, 0), Quaternion.identity, new Vector3(1.14f, .06f, .84f));
                    break;
                }
                case ContainerKind.Bau:
                case ContainerKind.Tesouro:
                {
                    float k = spot.Kind == ContainerKind.Tesouro ? 1.3f : 1f;
                    ExploreArt.Part(t, ExploreArt.Box(), wood, new Vector3(0, .3f * k, 0), Quaternion.identity, new Vector3(1f, .6f, .65f) * k);
                    for (int i = -1; i <= 1; i++) ExploreArt.Part(t, ExploreArt.Box(), brass, new Vector3(i * .38f * k, .3f * k, 0), Quaternion.identity, new Vector3(.07f, .62f, .67f) * k);
                    var pivot = new GameObject("Tampa").transform; pivot.SetParent(t, false); pivot.localPosition = new Vector3(0, .6f * k, -.32f * k);
                    ExploreArt.Part(pivot, ExploreArt.Cyl(), wood, new Vector3(0, 0, .32f * k), Quaternion.Euler(0, 0, 90), new Vector3(.64f, 1f, .64f) * k);
                    ExploreArt.Part(pivot, ExploreArt.Box(), brass, new Vector3(0, .02f * k, .66f * k), Quaternion.identity, new Vector3(.12f, .16f, .04f) * k);   // lock plate
                    v.lid = pivot;
                    if (spot.Kind == ContainerKind.Tesouro)
                        ExploreArt.Part(t, ExploreArt.Sphere(), ExploreArt.Glowing(new Color(1f, .8f, .3f), new Color(1f, .7f, .2f), .8f), new Vector3(0, .62f * k, 0), Quaternion.identity, new Vector3(.8f, .25f, .5f) * k);   // heaped gold
                    break;
                }
                case ContainerKind.Urna:
                {
                    var clay = ExploreArt.Plain(Color.Lerp(new Color(.62f, .36f, .22f), new Color(.45f, .5f, .52f), r.Next()), .25f);
                    ExploreArt.Part(t, ExploreArt.Sphere(), clay, new Vector3(0, .45f, 0), Quaternion.identity, new Vector3(.7f, .8f, .7f));
                    ExploreArt.Part(t, ExploreArt.Cyl(), clay, new Vector3(0, .9f, 0), Quaternion.identity, new Vector3(.32f, .3f, .32f));
                    ExploreArt.Part(t, ExploreArt.Cyl(), brass, new Vector3(0, .5f, 0), Quaternion.identity, new Vector3(.72f, .06f, .72f));
                    v.lid = ExploreArt.Part(t, ExploreArt.Sphere(), clay, new Vector3(0, 1.06f, 0), Quaternion.identity, new Vector3(.36f, .14f, .36f));
                    break;
                }
                case ContainerKind.Veio:
                {
                    // a weathered boulder split open by a cluster of the resource; mining shrinks the cluster away
                    var def = ItemDb.Get(spot.Yield); var tint = def != null ? def.Tint : Color.gray;
                    bool glows = spot.Yield is ItemDb.Eter or ItemDb.Coral or ItemDb.SalNebular or ItemDb.Ambar or ItemDb.Seiva or ItemDb.Cogumelo or ItemDb.GasImpulso;
                    var ore = glows ? ExploreArt.Glowing(Color.Lerp(tint, Color.white, .25f), tint, spot.Yield == ItemDb.Ambar ? .5f : .9f)
                                    : ExploreArt.Metal(Color.Lerp(tint, new Color(.3f, .4f, .55f), .3f), .1f);
                    float s = r.Range(.9f, 1.4f);
                    ExploreArt.Part(t, ExploreArt.Rock(r.Int(0, 3)), stone, new Vector3(0, .35f * s, 0), Quaternion.Euler(r.Range(-10, 10), r.Range(0, 360), r.Range(-10, 10)), new Vector3(1.5f, 1f, 1.3f) * s);
                    var cluster = new GameObject("Tampa").transform; cluster.SetParent(t, false);
                    int n = r.Int(4, 8);
                    for (int i = 0; i < n; i++)
                    {
                        float a = r.Range(0, Mathf.PI * 2), d = r.Range(.1f, .6f) * s;
                        var pos = new Vector3(Mathf.Cos(a) * d, r.Range(.35f, .8f) * s, Mathf.Sin(a) * d);
                        var crot = Quaternion.Euler(r.Range(-35, 35), r.Range(0, 360), r.Range(-35, 35));
                        float h = r.Range(.35f, .9f) * s, w = h * r.Range(.25f, .4f);
                        ExploreArt.Part(cluster, ExploreArt.Crystal(), ore, pos, crot, new Vector3(w, h, w), false);
                    }
                    if (glows) v.light = ExploreArt.PointLight(t, new Vector3(0, 1.1f, 0), tint, 18, 4.5f);
                    v.lid = cluster;
                    break;
                }
                case ContainerKind.Cofre:
                {
                    var steel = ExploreArt.Metal(new Color(.32f, .34f, .38f), .25f);
                    ExploreArt.Part(t, ExploreArt.Box(), steel, new Vector3(0, .5f, 0), Quaternion.identity, new Vector3(.9f, 1f, .8f));
                    var door = new GameObject("Tampa").transform; door.SetParent(t, false); door.localPosition = new Vector3(-.42f, .5f, .41f);
                    ExploreArt.Part(door, ExploreArt.Box(), steel, new Vector3(.42f, 0, .02f), Quaternion.identity, new Vector3(.82f, .9f, .05f));
                    ExploreArt.Part(door, ExploreArt.Cyl(), brass, new Vector3(.42f, 0, .07f), Quaternion.Euler(90, 0, 0), new Vector3(.3f, .05f, .3f));   // dial
                    v.lid = door;
                    break;
                }
            }
            if (spot.Dig && spot.Kind != ContainerKind.Veio)
            {
                // buried: only the mound shows until it is dug up
                v.buried = true; t.localPosition = local - local.normalized * .9f;
            }
            v.restLocal = local; if (v.lid) v.lidPos = v.lid.localPosition;
            if (spot.Kind != ContainerKind.Veio) v.glint = ExploreArt.Glint(t, new Vector3(0, spot.Dig ? 1.6f : 1.4f, 0), TierColor(spot.Tier) * 1.2f, spot.Tier >= 3 ? .9f : .6f);
            if (spot.Tier >= 3) v.light = ExploreArt.PointLight(t, new Vector3(0, 1f, 0), TierColor(spot.Tier), 12, 5);
            return v;
        }

        public void SetOpened(bool instant = false)
        {
            if (Opened) return;
            Opened = true; openT = instant ? 1 : 0;
            if (glint) glint.gameObject.SetActive(false);
            if (light) light.enabled = false;
            if (instant) Apply(1);
        }

        void Update()
        {
            if (!Opened || openT >= 1) return;
            openT = Mathf.Min(1, openT + Time.deltaTime * 2.2f);
            Apply(Mathf.SmoothStep(0, 1, openT));
        }

        void Apply(float k)
        {
            if (buried) transform.localPosition = Vector3.Lerp(restLocal - restLocal.normalized * .9f, restLocal, k);
            if (!lid) return;
            switch (Kind)
            {
                case ContainerKind.Bau: case ContainerKind.Tesouro: lid.localRotation = Quaternion.Euler(-105 * k, 0, 0); break;
                case ContainerKind.Cofre: lid.localRotation = Quaternion.Euler(0, -100 * k, 0); break;
                case ContainerKind.Veio: lid.localScale = Vector3.one * Mathf.Max(.001f, 1 - k); if (light) light.enabled = false; break;
                default: lid.localPosition = lidPos + new Vector3(.25f, .05f, 0) * k; lid.localRotation = Quaternion.Euler(0, 0, 25 * k); break;
            }
        }
    }
}
