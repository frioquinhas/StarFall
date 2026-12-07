// The pirate's hands: inventory, blaster, looting and the network messages for exploration.
// Lives on the player prefab next to PirateNet. Like PirateNet's health, the inventory is kept by the
// owning client (saved locally per universe seed); the server decides who opens a container first,
// simulates bolts and creatures, and tells owners when they are hurt.
using System.Collections.Generic;
using Starfall.Net;
using Starfall.UI;
using Starfall.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Explore
{
    [DefaultExecutionOrder(-5)]
    public sealed class ExplorerNet : NetworkBehaviour
    {
        public static ExplorerNet Local { get; private set; }
        /// <summary>True while the local pirate aims a blaster (PirateNet turns the body to the camera).</summary>
        public static bool LocalAiming => Local != null && Local.aiming;

        public NetworkVariable<uint> Weapon = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<bool> Aim = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public Inventory Inv { get; private set; }
        public float Heat { get; private set; }          // 0..100
        public bool Overheated { get; private set; }
        public BlasterSpec Spec => Inv != null && !Inv.EquippedBlaster.Empty ? BlasterGen.Make(Inv.EquippedBlaster.Seed) : null;
        public bool Drawn => drawn && Spec != null;

        PirateNet pirate; BlasterView view; SabreView sabre;
        bool aiming, drawn = true; float nextShot; uint shotCounter; float regenUntil, regenRate;
        float saveAt = -1; string saveKey;
        float savedDistance = -1;
        float digProgress; ulong digId;

        public override void OnNetworkSpawn()
        {
            pirate = GetComponent<PirateNet>();
            if (!Application.isBatchMode) { view = BlasterView.Attach(this); sabre = SabreView.Attach(transform); }
            Weapon.OnValueChanged += (_, w) => view?.SetWeapon(w);
            view?.SetWeapon(Weapon.Value);
            if (IsOwner)
            {
                Local = this;
                Inv = new Inventory();
                Inv.Changed += OnInvChanged;
                LoadInventory();
            }
            if (IsServer && !IsOwner) OpenedSyncRpc(ExploreWorld.Server?.OpenedArray() ?? new ulong[0]);
        }

        public override void OnNetworkDespawn()
        {
            if (Local == this) { SaveNow(); Local = null; }
            view?.Dispose(); sabre?.Dispose();
        }

        // ---------------- inventory and save ----------------
        string SaveKey()
        {
            var U = Universe.Instance; string seed = U != null && U.Sys != null ? U.Sys.Seed : "x";
            return $"starfall.inv.{seed}.{StarfallGame.PlayerName}";
        }

        void LoadInventory()
        {
            saveKey = null;
            var key = SaveKey();
            if (!Inv.Deserialize(PlayerPrefs.GetString(key, "")))
            {
                // a new pirate: a plain pistol, a few bandages and some biscuits
                Inv.Add(new ItemStack(ItemDb.Blaster, 1, BlasterGen.Starter(OwnerClientId + (ulong)Random.Range(0, 9999))));
                Inv.Add(new ItemStack(ItemDb.KitMedico, 2));
                Inv.Add(new ItemStack(ItemDb.Racao, 4));
                Inv.Add(new ItemStack(ItemDb.CelulaFrio, 2));
                Inv.Add(new ItemStack(ItemDb.GranadaEter, 2));
                Inv.Credits = 250; Inv.Equipped = 0;
            }
            saveKey = key;
            OnInvChanged();
        }

        void OnInvChanged()
        {
            Weapon.Value = drawn && !Inv.EquippedBlaster.Empty ? Inv.EquippedBlaster.Seed : 0;
            if (saveKey != null) saveAt = Time.time + 1.5f;
            ExploreHud.Refresh();
        }

        void SaveNow()
        {
            if (Inv == null || saveKey == null) return;
            PlayerPrefs.SetString(saveKey, Inv.Serialize()); PlayerPrefs.Save(); saveAt = -1;
        }

        public void Equip(int slot)
        {
            if (slot < 0 || slot >= Inv.Slots.Length || Inv.Slots[slot].Id != ItemDb.Blaster) return;
            Inv.Equipped = slot; drawn = true; Heat = 0; Overheated = false;
            Hud.Toast($"Empunhas: {Inv.Slots[slot].Name}");
            Sfx.Play(Sfx.Clip.Equip, transform.position, .6f);
            Inv.Touch();
        }

        public void Use(int slot)
        {
            if (slot < 0 || slot >= Inv.Slots.Length) return;
            var st = Inv.Slots[slot]; var d = st.Def; if (d == null) return;
            switch (d.Kind)
            {
                case ItemKind.Blaster: Equip(slot); return;
                case ItemKind.Equipamento:
                {
                    bool was = Inv.IsWorn(slot); Inv.Wear(slot);
                    Hud.Toast(was ? $"Tiraste: {st.Name}" : $"Vestiste: {st.Name}. {GearGen.Make(st.Seed).Desc}");
                    Sfx.Play(Sfx.Clip.Equip, transform.position, .5f, .8f);
                    return;
                }
                case ItemKind.Consumivel:
                    if (st.Id == ItemDb.GranadaEter) { Hud.Toast("Fecha o inventário e carrega em T para lançar a granada."); return; }
                    if (st.Id == ItemDb.CelulaFrio) { Heat = 0; Overheated = false; Hud.Toast("Blaster arrefecido."); Sfx.Play(Sfx.Clip.Vent, transform.position, .7f); }
                    else
                    {
                        if (pirate.Health >= PirateNet.MaxHealth - .5f) { Hud.Toast("Já estás de perfeita saúde."); return; }
                        pirate.Heal(d.Heal);
                        if (st.Id == ItemDb.Tonico) { regenUntil = Time.time + 12f; regenRate = 2.5f; }
                        Hud.Toast($"Usaste {d.Name}.");
                        Sfx.Play(Sfx.Clip.Heal, transform.position, .6f);
                    }
                    Inv.Take(slot, 1);
                    return;
                default:
                    if (st.Id == ItemDb.MapaRasgado && ExploreWorld.Instance != null)
                    {
                        bool ok = ExploreWorld.Instance.RevealTreasure(out var msg);
                        Hud.Toast(msg);
                        if (ok) { Inv.Take(slot, 1); Sfx.Play(Sfx.Clip.Loot, transform.position, .6f, .8f); ExploreHud.ToggleInventory(false); }
                        return;
                    }
                    Hud.Toast($"{st.Name}: {d.Desc} Vale {st.UnitValue} dobrões no porto.");
                    return;
            }
        }

        public void Drop(int slot)
        {
            var st = Inv.Take(slot, 999);
            if (!st.Empty) Hud.Toast($"Deitaste fora: {st.Name}{(st.Count > 1 ? " ×" + st.Count : "")}");
        }

        public void SellAtPort()
        {
            int g = Inv.SellLoot();
            if (g > 0) { Hud.Toast($"Vendeste o saque por {g:N0} dobrões. Bolsa: {Inv.Credits:N0}."); Sfx.Play(Sfx.Clip.Coins, transform.position, .8f); }
            else Hud.Toast("Não tens nada para vender. Os mercadores só compram recursos e valiosos.");
        }

        // ---------------- owner tick ----------------
        void Update()
        {
            if (!IsSpawned) return;
            sabre?.Tick();
            if (!IsOwner) { view?.Tick(Aim.Value, false, 0); return; }
            if (saveAt > 0 && Time.time > saveAt) SaveNow();
            float dt = Time.deltaTime;
            var spec = Spec;
            // passive cooling; an overheated blaster locks until it is cold again
            float cool = spec != null ? spec.CoolRate : 30f;
            if (Time.time > nextShot + .25f || Overheated) Heat = Mathf.Max(0, Heat - cool * (Overheated ? .8f : 1f) * dt);
            if (Overheated && Heat <= 0) { Overheated = false; Sfx.Play(Sfx.Clip.Ready, transform.position, .5f); }
            if (Time.time < regenUntil) pirate.Heal(regenRate * dt);
            float charm = Inv.Regen; if (charm > 0) pirate.Heal(charm * dt);
            UpdateLamp();

            bool hands = pirate != null && pirate.HandsFree && !ExploreHud.InventoryOpen;
            if (!GameInput.Blocked && !ExploreHud.InventoryOpen)
            {
                if (GameInput.Down(KeyCode.Tab)) ExploreHud.ToggleInventory(true);
                if (GameInput.Down(KeyCode.G) && Inv.Equipped >= 0) { drawn = !drawn; OnInvChanged(); Hud.Toast(drawn ? "Blaster em punho." : "Blaster no coldre."); }
                if (GameInput.Down(KeyCode.Q)) QuickHeal();
                if (GameInput.Down(KeyCode.T) && hands) ThrowGrenade();
                if (GameInput.Down(KeyCode.R) && spec != null && Heat > 10 && !Overheated) { Overheated = true; Sfx.Play(Sfx.Clip.Vent, transform.position, .7f); Hud.Toast("A ventilar o blaster…"); }
                if (GameInput.Down(KeyCode.V) && pirate.OnPort) SellAtPort();
                for (int k = 0; k < 9; k++) if (GameInput.Down(KeyCode.Alpha1 + k)) QuickSlot(k);
            }
            else if (ExploreHud.InventoryOpen && (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape))) ExploreHud.ToggleInventory(false);

            bool wantAim = hands && Drawn && !GameInput.Blocked && Cursor.lockState == CursorLockMode.Locked && Input.GetMouseButton(1);
            SetAim(wantAim);
            bool trigger = hands && Drawn && !GameInput.Blocked && Cursor.lockState == CursorLockMode.Locked && (spec.Auto ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0));
            if (trigger) TryFire(spec);
            bool slash = hands && !Drawn && !GameInput.Blocked && Cursor.lockState == CursorLockMode.Locked && Input.GetMouseButtonDown(0);
            if (slash) Swing();
            view?.Tick(aiming, true, Heat / 100f);
            Interact(dt);
        }

        Light lamp;
        void UpdateLamp()
        {
            var g = Inv.Worn(GearSlot.Lanterna);
            if (g == null) { if (lamp) lamp.enabled = false; return; }
            if (!lamp) lamp = ExploreArt.PointLight(transform, new Vector3(-.25f, 1.7f, .1f), new Color(1f, .82f, .6f), 0, 1);
            lamp.enabled = true; lamp.range = g.LightRange; lamp.intensity = 40 + g.LightRange * 4;
        }

        void SetAim(bool on)
        {
            if (on == aiming) return;
            aiming = on; Aim.Value = on;
            var rig = CameraRig.Instance; if (!rig) return;
            if (on) { savedDistance = rig.Distance; rig.Distance = Mathf.Min(rig.Distance, 2.4f); }
            else if (savedDistance > 0) { rig.Distance = savedDistance; savedDistance = -1; }
        }

        void QuickHeal()
        {
            int best = -1;
            for (int i = 0; i < Inv.Slots.Length; i++) if (Inv.Slots[i].Id == ItemDb.KitMedico) { best = i; break; }
            if (best < 0) for (int i = 0; i < Inv.Slots.Length; i++) if (Inv.Slots[i].Id == ItemDb.Racao || Inv.Slots[i].Id == ItemDb.Tonico) { best = i; break; }
            if (best < 0) { Hud.Toast("Não tens kits médicos nem rações."); return; }
            Use(best);
        }

        float nextSwing;
        void Swing()
        {
            if (Time.time < nextSwing) return;
            nextSwing = Time.time + SabreView.SwingTime + .08f;
            sabre?.Swing();
            Sfx.Play(Sfx.Clip.Swish, transform.position, .6f, Random.Range(.9f, 1.15f));
            var cam = Camera.main;
            var fwd = cam ? Vector3.ProjectOnPlane(cam.transform.forward, transform.up) : transform.forward;
            if (fwd.sqrMagnitude < .01f) fwd = transform.forward;
            var origin = transform.position + transform.up * 1.1f;
            FloatingOrigin.Encode(origin, out var sec, out var off);
            SwingRpc(sec, off, fwd.normalized);
        }

        float nextThrow;
        void ThrowGrenade()
        {
            if (Time.time < nextThrow) return;
            if (!Inv.TakeId(ItemDb.GranadaEter, 1)) { Hud.Toast("Não tens granadas de éter."); return; }
            nextThrow = Time.time + .8f;
            var cam = Camera.main;
            var fwd = cam ? cam.transform.forward : transform.forward;
            var up = transform.up;
            var origin = transform.position + up * 1.6f + transform.forward * .4f;
            var vel = (fwd + up * .25f).normalized * ExploreServer.GrenadeSpeed;
            Bolts.Lob(origin, vel);
            FloatingOrigin.Encode(origin, out var sec, out var off);
            ThrowRpc(sec, off, vel);
            int left = Inv.Count(ItemDb.GranadaEter);
            Hud.Toast(left > 0 ? $"Granada lançada! ({left} restantes)" : "Granada lançada! Era a última.");
        }

        void QuickSlot(int k)
        {
            int n = 0;
            for (int i = 0; i < Inv.Slots.Length; i++) if (Inv.Slots[i].Id == ItemDb.Blaster) { if (n == k) { Equip(i); return; } n++; }
        }

        void TryFire(BlasterSpec spec)
        {
            if (Time.time < nextShot) return;
            if (Overheated) { if (Input.GetMouseButtonDown(0)) Sfx.Play(Sfx.Clip.Click, transform.position, .5f); return; }
            nextShot = Time.time + spec.Interval;
            var cam = Camera.main; if (!cam) return;
            var muzzle = view != null ? view.Muzzle : transform.position + transform.up * 1.3f + transform.forward * .6f;
            // aim where the crosshair points: find the first thing along the camera ray, then fire at it from the muzzle
            var camRay = new Ray(cam.transform.position, cam.transform.forward);
            var aimPoint = camRay.GetPoint(spec.Range);
            float hitT = ExploreWorld.Instance ? ExploreWorld.Instance.ClientRaycast(camRay, spec.Range, OwnerClientId) : -1;
            if (hitT > 0) aimPoint = camRay.GetPoint(hitT);
            var dir = (aimPoint - muzzle).normalized;
            if (Vector3.Dot(dir, cam.transform.forward) < .2f) dir = cam.transform.forward;
            uint seed = (uint)(OwnerClientId * 7919u) ^ (++shotCounter * 2654435761u);
            Bolts.Shoot(muzzle, dir, spec, seed, true);
            FloatingOrigin.Encode(muzzle, out var sec, out var off);
            FireRpc(sec, off, dir, spec.Seed, seed);
            Heat += spec.HeatPerShot;
            if (Heat >= 100) { Heat = 100; Overheated = true; Sfx.Play(Sfx.Clip.Overheat, transform.position, .8f); Hud.Toast("Blaster sobreaquecido! Espera que arrefeça (R ventila, células de arrefecimento ajudam)."); }
            view?.Recoil();
        }

#if UNITY_EDITOR
        /// <summary>Test hook: fire the drawn blaster at a world point, ignoring cooldown.</summary>
        public void DebugFire(Vector3 at)
        {
            var spec = Spec; if (spec == null) return;
            var muzzle = view != null ? view.Muzzle : transform.position + transform.up * 1.3f;
            var dir = (at - muzzle).normalized; uint seed = (uint)(OwnerClientId * 7919u) ^ (++shotCounter * 2654435761u);
            Bolts.Shoot(muzzle, dir, spec, seed, true); FloatingOrigin.Encode(muzzle, out var sec, out var off); FireRpc(sec, off, dir, spec.Seed, seed); view?.Recoil();
        }

        /// <summary>Test hook: lob a grenade toward a world point (no item needed).</summary>
        public void DebugThrow(Vector3 at)
        {
            var origin = transform.position + transform.up * 1.6f;
            var vel = ((at - origin).normalized + transform.up * .35f).normalized * ExploreServer.GrenadeSpeed;
            Bolts.Lob(origin, vel); FloatingOrigin.Encode(origin, out var sec, out var off); ThrowRpc(sec, off, vel);
        }

        /// <summary>Test hook: a sabre swing.</summary>
        public void DebugSwing() { drawn = false; OnInvChanged(); nextSwing = 0; Swing(); }
#endif

        // ---------------- looting ----------------
        void Interact(float dt)
        {
            var W = ExploreWorld.Instance; if (W == null || GameInput.Blocked) { ExploreHud.Prompt = ""; return; }
            var target = W.NearestLootable(transform.position, 2.6f);
            if (target == null)
            {
                var poi = W.NearestReadable(transform.position, 4f);
                ExploreHud.Prompt = poi != null ? $"E — ler a inscrição do {poi.Name}" : "";
                if (poi != null && GameInput.Down(KeyCode.E)) ExploreHud.ShowLore(poi.Name, poi.Lore);
                digProgress = 0; return;
            }
            if (target.Dig)
            {
                bool holding = Input.GetKey(KeyCode.E) && !GameInput.Blocked;
                if (digId != target.Id) { digId = target.Id; digProgress = 0; }
                digProgress = holding ? digProgress + dt / 2.5f : Mathf.Max(0, digProgress - dt);
                string verb = target.Mine ? "minerar" : "cavar";
                ExploreHud.Prompt = holding ? $"A {verb}… {Mathf.RoundToInt(digProgress * 100)}%" : $"Mantém E — {verb}: {target.Label}";
                if (holding && Random.value < dt * 4) Sfx.Play(target.Mine ? Sfx.Clip.Impact : Sfx.Clip.Dig, transform.position, target.Mine ? .3f : .5f, target.Mine ? Random.Range(1.6f, 2.2f) : 1f);
                if (digProgress >= 1) { digProgress = 0; OpenRpc(target.Id); }
                return;
            }
            ExploreHud.Prompt = $"E — abrir: {target.Label}";
            if (GameInput.Down(KeyCode.E)) OpenRpc(target.Id);
        }

        void ReceiveLoot(ulong id)
        {
            var W = ExploreWorld.Instance;
            var items = W != null ? W.Contents(id) : null;
            W?.MarkOpened(id);
            if (items == null || items.Count == 0) { Hud.Toast("Vazio. Alguém chegou primeiro… ou nunca houve nada."); return; }
            Sfx.Play(Sfx.Clip.Loot, transform.position, .8f);
            foreach (var it in items)
            {
                int got = it.Id == ItemDb.Dobrao ? AddCoins(it.Count) : Inv.Add(it);
                if (got > 0) ExploreHud.Feed(new ItemStack(it.Id, got, it.Seed));
                if (got < it.Count) ExploreHud.Feed(new ItemStack(it.Id, it.Count - got, it.Seed), true);
            }
        }

        int AddCoins(int n) { Inv.Credits += n; Inv.Touch(); return n; }   // dobrões are the currency

        // ---------------- RPCs ----------------
        // positions on the wire are (sector, offset) pairs: every machine has its own floating origin
        [Rpc(SendTo.Server)]
        void FireRpc(Vector3Int sector, Vector3 offset, Vector3 dir, uint weapon, uint shotSeed, RpcParams rpc = default)
        {
            ExploreWorld.Server?.Fire(rpc.Receive.SenderClientId, FloatingOrigin.Decode(sector, offset), dir, weapon, shotSeed);
            ShotFxRpc(sector, offset, dir, weapon, shotSeed);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ShotFxRpc(Vector3Int sector, Vector3 offset, Vector3 dir, uint weapon, uint shotSeed)
        {
            if (IsOwner) return;   // the shooter already drew it
            Bolts.Shoot(FloatingOrigin.Decode(sector, offset), dir, BlasterGen.Make(weapon), shotSeed, false);
            view?.Recoil();
        }

        [Rpc(SendTo.Server)]
        void SwingRpc(Vector3Int sector, Vector3 offset, Vector3 fwd, RpcParams rpc = default)
        {
            ExploreWorld.Server?.Melee(rpc.Receive.SenderClientId, FloatingOrigin.Decode(sector, offset), fwd);
            SwingFxRpc();
        }

        [Rpc(SendTo.ClientsAndHost)]
        void SwingFxRpc()
        {
            if (IsOwner) return;
            sabre?.Swing();
            Sfx.Play(Sfx.Clip.Swish, transform.position, .5f);
        }

        [Rpc(SendTo.Server)]
        void ThrowRpc(Vector3Int sector, Vector3 offset, Vector3 vel, RpcParams rpc = default)
        {
            ExploreWorld.Server?.Throw(rpc.Receive.SenderClientId, FloatingOrigin.Decode(sector, offset), vel);
            ThrowFxRpc(sector, offset, vel);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ThrowFxRpc(Vector3Int sector, Vector3 offset, Vector3 vel)
        {
            if (IsOwner) return;
            Bolts.Lob(FloatingOrigin.Decode(sector, offset), vel);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void NpcShotRpc(Vector3Int sector, Vector3 offset, Vector3 dir, uint weapon, uint shotSeed) => Bolts.Shoot(FloatingOrigin.Decode(sector, offset), dir, BlasterGen.Make(weapon), shotSeed, false);

        [Rpc(SendTo.Owner)]
        public void HurtRpc(float dmg, FixedString128Bytes cause)
        {
            if (pirate == null) return;
            dmg *= 1f - (Inv != null ? Inv.Armor : 0);
            pirate.ApplyDamage(dmg, cause.ToString());
            ExploreHud.Hurt(dmg);
            Sfx.Play(Sfx.Clip.Hurt, transform.position, .7f);
        }

        [Rpc(SendTo.Owner)]
        public void HitMarkRpc(bool kill) { ExploreHud.HitMark(kill); Sfx.Play(kill ? Sfx.Clip.Kill : Sfx.Clip.HitMark, transform.position, kill ? .6f : .35f); }

        [Rpc(SendTo.Server)]
        void OpenRpc(ulong id, RpcParams rpc = default)
        {
            var S = ExploreWorld.Server; if (S == null) return;
            if (S.TryOpen(id, rpc.Receive.SenderClientId)) { GrantRpc(id); OpenedRpc(id); }
            else DeniedRpc(id);
        }

        [Rpc(SendTo.Owner)] void GrantRpc(ulong id) => ReceiveLoot(id);
        [Rpc(SendTo.Owner)] void DeniedRpc(ulong id) { ExploreWorld.Instance?.MarkOpened(id); Hud.Toast("Já foi saqueado."); }
        [Rpc(SendTo.ClientsAndHost)] void OpenedRpc(ulong id) => ExploreWorld.Instance?.MarkOpened(id);
        [Rpc(SendTo.Owner)] void OpenedSyncRpc(ulong[] ids) { if (ids != null) foreach (var id in ids) ExploreWorld.Instance?.MarkOpened(id); }

        [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable)]
        public void CreaturesRpc(CreatureSnap[] snaps) => ExploreWorld.Instance?.OnSnapshot(snaps);

        [Rpc(SendTo.ClientsAndHost)]
        public void CreatureDiedRpc(ulong id, byte planet, byte species, Vector3 local, Vector3 fwd, ulong carcass, ulong killer)
            => ExploreWorld.Instance?.OnCreatureDied(id, planet, species, local, fwd, carcass, killer);
    }
}
