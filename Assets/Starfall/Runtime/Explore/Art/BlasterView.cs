// The blaster in the pirate's hand, built from its spec: brass barrel(s), a wooden grip and stock,
// a drum or flared muzzle, and the ether crystal in the breech that glows hotter as it heats up.
using Starfall.Net;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class BlasterView
    {
        Transform holder, gun, crystalT, muzzle; Material crystalMat; uint current = uint.MaxValue; BlasterSpec spec;
        Transform owner; float recoil; Light muzzleLight; float flash; PirateNet pirate; Vector3 posePos = new Vector3(.26f, 1.02f, .22f); Quaternion poseRot = Quaternion.Euler(35, 0, 0);

        public Vector3 Muzzle => muzzle ? muzzle.position : owner.position + owner.up * 1.3f + owner.forward * .6f;

        public static BlasterView Attach(ExplorerNet net)
        {
            var v = new BlasterView { owner = net.transform, pirate = net.GetComponent<PirateNet>() };
            v.holder = new GameObject("Blaster").transform; v.holder.SetParent(net.transform, false);
            return v;
        }

        public void SetWeapon(uint seed)
        {
            if (seed == current) return;
            current = seed;
            if (gun) Object.Destroy(gun.gameObject);
            gun = null; muzzle = null; crystalT = null; spec = null;
            if (seed == 0) return;
            spec = BlasterGen.Make(seed);
            gun = new GameObject(spec.Name).transform; gun.SetParent(holder, false);
            var metal = ExploreArt.Metal(spec.Metal, .05f); var wood = ExploreArt.Plain(spec.Wood, .35f); var brass = ExploreArt.Brass();
            float L = spec.BarrelLength;
            var art = ExploreArt.Prefab("Blaster" + spec.Type);
            GameObject lib = null;
            if (!art)
            {
                // the art thread's Blender weapons, when present: pistols for hand guns, the rifle for long guns
                string libName = spec.Type is BlasterType.Garrucha or BlasterType.Trovao ? "PistolaBlaster" : "RifleBlaster";
                try { lib = Starfall.Art.ArtLibrary.Weapon(libName, gun); } catch (System.Exception e) { Debug.LogException(e); }
            }
            if (art) { var inst = Object.Instantiate(art, gun); muzzle = inst.transform.Find("Boca") ?? inst.transform; }
            else if (lib)
            {
                if (spec.Type == BlasterType.Trovao) lib.transform.localScale = Vector3.one * 1.35f;
                if (spec.Type == BlasterType.Bacamarte) lib.transform.localScale = new Vector3(1.2f, 1.2f, .85f);
                var grip = FindDeep(lib.transform, "Grip");
                muzzle = FindDeep(lib.transform, "Muzzle") ?? lib.transform;
                // the Blender export may keep its barrel on another axis: turn the model so grip → muzzle points along +Z (and keep it upright)
                if (grip && muzzle != lib.transform)
                {
                    var barrel = gun.InverseTransformDirection(muzzle.position - grip.position);
                    if (barrel.sqrMagnitude > 1e-6f)
                    {
                        // screenshots (explore-07/09) show the exported markers put the muzzle toward the stock, so aim the grip→muzzle line backwards
                        var fix = Quaternion.FromToRotation(barrel.normalized, Vector3.back);
                        lib.transform.localRotation = fix * lib.transform.localRotation;
                        var upNow = gun.InverseTransformDirection(lib.transform.up);
                        float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(upNow, Vector3.forward), Vector3.up, Vector3.forward);
                        if (Mathf.Abs(roll) > 1f && Mathf.Abs(Vector3.Dot(upNow, Vector3.forward)) < .9f) lib.transform.localRotation = Quaternion.AngleAxis(roll, Vector3.forward) * lib.transform.localRotation;
                    }
                }
                if (grip) lib.transform.localPosition += gun.InverseTransformPoint(lib.transform.position) - gun.InverseTransformPoint(grip.position);
                if (grip && muzzle != lib.transform)
                {
                    // bolts leave from the true barrel end: the model's furthest point along +Z
                    float reach = .3f;
                    foreach (var rend in lib.GetComponentsInChildren<Renderer>())
                    {
                        var bb = rend.bounds;
                        for (int ci = 0; ci < 8; ci++)
                        {
                            var corner = bb.center + Vector3.Scale(bb.extents, new Vector3((ci & 1) == 0 ? -1 : 1, (ci & 2) == 0 ? -1 : 1, (ci & 4) == 0 ? -1 : 1));
                            reach = Mathf.Max(reach, gun.InverseTransformPoint(corner).z);
                        }
                    }
                    var tipT = new GameObject("Boca").transform; tipT.SetParent(gun, false); tipT.localPosition = new Vector3(0, .03f, reach); muzzle = tipT;
                }
                // the ether crystal still glows on top so heat shows on every gun
                crystalMat = new Material(ExploreArt.Glowing(Color.Lerp(spec.Bolt, Color.white, .5f), spec.Bolt, 1.2f));
                crystalT = ExploreArt.Part(gun, ExploreArt.Crystal(), crystalMat, new Vector3(0, .07f, .08f), Quaternion.Euler(90, 0, 0), new Vector3(.035f, .08f, .035f), false);
            }
            else
            {
                // grip, receiver, barrel(s) along +Z
                ExploreArt.Part(gun, ExploreArt.Box(), wood, new Vector3(0, -.08f, -.02f), Quaternion.Euler(18, 0, 0), new Vector3(.045f, .14f, .06f), false);
                ExploreArt.Part(gun, ExploreArt.Box(), metal, new Vector3(0, 0, .06f), Quaternion.identity, new Vector3(.06f, .07f, .16f), false);
                ExploreArt.Part(gun, ExploreArt.Box(), brass, new Vector3(0, -.045f, .05f), Quaternion.identity, new Vector3(.012f, .03f, .06f), false);   // trigger guard
                for (int i = 0; i < spec.Barrels; i++)
                {
                    float x = spec.Barrels == 2 ? (i == 0 ? -.022f : .022f) : 0;
                    ExploreArt.Part(gun, ExploreArt.Cyl(), metal, new Vector3(x, .015f, .14f + L / 2), Quaternion.Euler(90, 0, 0), new Vector3(.035f, L, .035f), false);
                    for (int b = 1; b <= 2; b++) ExploreArt.Part(gun, ExploreArt.Cyl(), brass, new Vector3(x, .015f, .14f + L * b / 3), Quaternion.Euler(90, 0, 0), new Vector3(.045f, .015f, .045f), false);
                }
                if (spec.Flare) ExploreArt.Part(gun, ExploreArt.Crystal(), brass, new Vector3(0, .015f, .14f + L + .03f), Quaternion.Euler(-90, 0, 0), new Vector3(.16f, .12f, .16f), false);
                if (spec.Stock) ExploreArt.Part(gun, ExploreArt.Box(), wood, new Vector3(0, -.03f, -.2f), Quaternion.Euler(-8, 0, 0), new Vector3(.05f, .09f, .32f), false);
                if (spec.Drum) ExploreArt.Part(gun, ExploreArt.Cyl(), brass, new Vector3(0, .01f, .12f), Quaternion.Euler(90, 0, 0), new Vector3(.1f, .07f, .1f), false);
                if (spec.Type == BlasterType.Mosquete) ExploreArt.Part(gun, ExploreArt.Cyl(), brass, new Vector3(0, .07f, .2f), Quaternion.Euler(90, 0, 0), new Vector3(.03f, .2f, .03f), false);   // spyglass sight
                // ether crystal in a brass cage on top of the breech
                crystalMat = new Material(ExploreArt.Glowing(Color.Lerp(spec.Bolt, Color.white, .5f), spec.Bolt, 1.2f));
                crystalT = ExploreArt.Part(gun, ExploreArt.Crystal(), crystalMat, new Vector3(0, .055f, .06f), Quaternion.Euler(90, 0, 0), new Vector3(.04f, .1f, .04f), false);
                ExploreArt.Part(gun, ExploreArt.Arc(Mathf.PI), brass, new Vector3(0, .04f, .06f), Quaternion.Euler(0, 90, 0), new Vector3(.035f, .04f, .1f), false);
                var m = new GameObject("Boca").transform; m.SetParent(gun, false); m.localPosition = new Vector3(0, .015f, .16f + L + (spec.Flare ? .08f : 0));
                muzzle = m;
            }
            muzzleLight = ExploreArt.PointLight(muzzle, Vector3.zero, spec.Bolt, 0, 6);
        }

        public void Tick(bool aiming, bool owner, float heat01)
        {
            if (!holder) return;
            float dt = Time.deltaTime;
            recoil = Mathf.Max(0, recoil - dt * 6);
            // hip: held low at the side; aiming: raised to the shoulder, pointing ahead
            var hip = new Vector3(.26f, 1.02f, .22f); var aim = new Vector3(.22f, 1.38f, .38f);
            posePos = Vector3.Lerp(posePos, aiming ? aim : hip, 1 - Mathf.Exp(-dt * 14));
            holder.localPosition = posePos - Vector3.forward * recoil * .06f;
            var aimRot = Quaternion.identity;
            if (aiming && owner && Camera.main)
            {
                // tilt the gun to the camera's pitch so bolts visibly leave along the aim
                var local = holder.parent.InverseTransformDirection(Camera.main.transform.forward);
                aimRot = Quaternion.LookRotation(new Vector3(0, local.y, Mathf.Max(.2f, new Vector2(local.x, local.z).magnitude)));
            }
            poseRot = Quaternion.Slerp(poseRot, aiming ? aimRot * Quaternion.Euler(-recoil * 12, 0, 0) : Quaternion.Euler(18, 0, 0), 1 - Mathf.Exp(-dt * 14));
            holder.localRotation = poseRot;
            // with an animated character, the gun sits in the right hand (orientation still follows the body and the aim)
            var ch = pirate != null ? pirate.Character : null;
            if (ch != null)
            {
                ch.Aiming = gun != null;   // the pistol idle pose when standing with a gun drawn
                ch.AimHeld = gun != null && aiming;   // arms keep aiming while the legs walk/run
                if (ch.RightHand != null && gun != null)
                {
                    // orient from the visible model (it may face differently from the network root), then sit in the hand
                    var basis = ch.transform.rotation * Quaternion.Inverse(this.owner.rotation);
                    holder.rotation = basis * holder.rotation;
                    holder.position = ch.RightHand.position - holder.forward * recoil * .06f;
                }
            }
            if (crystalMat && spec != null) crystalMat.SetColor("_EmissiveColor", Color.Lerp(spec.Bolt, new Color(1f, .35f, .1f), heat01 * heat01) * (1.2f + heat01 * 3f));
            flash = Mathf.Max(0, flash - dt * 14);
            if (muzzleLight) muzzleLight.intensity = flash * 120f;
        }

        public void Recoil() { recoil = 1; flash = 1; }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var f = FindDeep(t.GetChild(i), name); if (f) return f; }
            return null;
        }

        public void Dispose() { if (holder) Object.Destroy(holder.gameObject); }
    }
}
