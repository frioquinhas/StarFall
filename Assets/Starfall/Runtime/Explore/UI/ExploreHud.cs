// Exploration overlay: blaster and heat gauge, purse, crosshair with hit markers, the creature under
// the crosshair, loot prompts and the loot feed, discovery banners, POI markers, damage flash, the
// inventory screen (Tab) and the lore reader. Its own canvas above the main HUD.
using System.Collections.Generic;
using Starfall.Net;
using Starfall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Starfall.Explore
{
    public sealed class ExploreHud : MonoBehaviour
    {
        static ExploreHud I;
        public static string Prompt = "";
        public static bool InventoryOpen => I && I.inv.activeSelf;

        Canvas canvas; GameObject root, inv, lore, weapon;
        Text weaponName, weaponStats, purse, prompt, cross, hitX, targetName, banner, bannerSub, loreTitle, loreText, invTitle, invDetail;
        Image heatFill, heatBack, targetBar, targetBack, hurt;
        readonly List<(Text t, float until)> feed = new();
        readonly List<Text> markers = new();
        readonly List<(Image bg, Text label)> slots = new();
        int selected = -1; float hitUntil, bannerUntil, loreUntil, hurtA; bool hitKill; bool dirty = true;
        Button useBtn, dropBtn, benchBtn;
        GameObject bench, detail; bool benchOpen; readonly List<(Image bg, Text label)> recipeRows = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode || I) return;
            var go = new GameObject("Explore.Hud"); DontDestroyOnLoad(go); go.AddComponent<ExploreHud>();
        }

        void Awake()
        {
            I = this;
            var go = new GameObject("Interface Exploração"); DontDestroyOnLoad(go);
            canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 12;
            var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            go.AddComponent<GraphicRaycaster>();
            root = UiKit.Rect(canvas.transform, "Raiz", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject;
            var full = new Vector2(.5f, .5f);

            hurt = UiKit.Panel(root.transform, "Dano", full, full, Vector2.zero, new Vector2(4000, 3000), new Color(.6f, .05f, .02f, 0)); hurt.raycastTarget = false;

            // weapon card, bottom right
            var w = UiKit.Panel(root.transform, "Arma", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-20, 20), new Vector2(430, 118));
            weapon = w.gameObject;
            weaponName = UiKit.Label(w.transform, "", 20, UiKit.Brass2, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(210, -22), new Vector2(400, 28), FontStyle.Bold);
            weaponStats = UiKit.Label(w.transform, "", 14, UiKit.Ink, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(210, -50), new Vector2(400, 22));
            heatBack = UiKit.Panel(w.transform, "Calor", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(15, 34), new Vector2(400, 10), new Color(1, 1, 1, .12f));
            heatFill = UiKit.Panel(w.transform, "Calor+", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(15, 34), new Vector2(0, 10), UiKit.Teal);
            purse = UiKit.Label(w.transform, "", 15, UiKit.Brass2, TextAnchor.LowerLeft, new Vector2(0, 0), new Vector2(0, 0), new Vector2(210, 12), new Vector2(400, 20));

            cross = UiKit.Label(root.transform, "·", 34, Color.white, TextAnchor.MiddleCenter, full, full, Vector2.zero, new Vector2(80, 80), FontStyle.Bold);
            hitX = UiKit.Label(root.transform, "✕", 30, Color.white, TextAnchor.MiddleCenter, full, full, Vector2.zero, new Vector2(80, 80), FontStyle.Bold);
            targetName = UiKit.Label(root.transform, "", 17, UiKit.Ink, TextAnchor.MiddleCenter, full, full, new Vector2(0, 92), new Vector2(600, 24));
            targetBack = UiKit.Panel(root.transform, "Vida alvo", full, full, new Vector2(0, 74), new Vector2(220, 6), new Color(0, 0, 0, .5f));
            targetBar = UiKit.Panel(root.transform, "Vida alvo+", full, new Vector2(0, .5f), new Vector2(-110, 74), new Vector2(220, 6), new Color(1f, .35f, .25f));
            prompt = UiKit.Label(root.transform, "", 22, UiKit.Teal, TextAnchor.MiddleCenter, full, full, new Vector2(0, -160), new Vector2(1200, 34), FontStyle.Bold);
            banner = UiKit.Label(root.transform, "", 40, UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -250), new Vector2(1400, 56), FontStyle.Bold);
            bannerSub = UiKit.Label(root.transform, "", 18, UiKit.Ink, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -296), new Vector2(1100, 50));
            BuildInventory(); BuildLore();
        }

        // ---------- static entry points ----------
        public static void Refresh() { if (I) I.dirty = true; }
        public static void HitMark(bool kill) { if (!I) return; I.hitUntil = Time.time + (kill ? .45f : .15f); I.hitKill = kill; }
        public static void Hurt(float dmg) { if (I) I.hurtA = Mathf.Min(.55f, I.hurtA + dmg / 60f + .12f); }
        public static void Discover(string name, string sub) { if (!I) return; I.banner.text = "◈ " + name; I.bannerSub.text = sub; I.bannerUntil = Time.time + 5f; }
        public static void Feed(ItemStack st, bool lost = false)
        {
            if (!I) return;
            var c = lost ? new Color(1f, .5f, .4f) : ItemDb.RarityColor(st.Rarity);
            var t = UiKit.Label(I.root.transform, (lost ? "Sem espaço: " : "+ ") + st.Name + (st.Count > 1 ? $"  ×{st.Count}" : ""), 18, c, TextAnchor.MiddleRight, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-240, 0), new Vector2(440, 26), st.Rarity >= Rarity.Raro ? FontStyle.Bold : FontStyle.Normal);
            I.feed.Add((t, Time.time + 5f));
            if (I.feed.Count > 8) { Destroy(I.feed[0].t.gameObject); I.feed.RemoveAt(0); }
        }
        public static void ShowLore(string title, string text)
        {
            if (!I) return; I.loreTitle.text = title; I.loreText.text = text; I.lore.SetActive(true); I.loreUntil = Time.time + 14f;
        }
        public static void ToggleInventory(bool on)
        {
            if (!I) return;
            I.inv.SetActive(on); StarfallGame.OverlayOpen = on;
            Cursor.lockState = on ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = on;
            I.selected = -1; I.dirty = true;
        }

        // ---------- inventory ----------
        void BuildInventory()
        {
            var full = new Vector2(.5f, .5f);
            var p = UiKit.Panel(root.transform, "Inventário", full, full, Vector2.zero, new Vector2(1060, 640), new Color(.04f, .05f, .11f, .9f));
            inv = p.gameObject;
            invTitle = UiKit.Label(p.transform, "", 26, UiKit.Brass2, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(330, -34), new Vector2(620, 40), FontStyle.Bold);
            UiKit.Label(p.transform, "Clique escolhe · 1-9 empunhar blasters · Q kit médico · G coldre · Tab fechar", 14, UiKit.Ink, TextAnchor.MiddleRight, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-260, -34), new Vector2(500, 30));
            for (int i = 0; i < Inventory.DefaultSlots; i++)
            {
                int idx = i; int cx = i % 6, cy = i / 6;
                var bg = UiKit.Panel(p.transform, "Slot" + i, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24 + cx * 106, -72 - cy * 106), new Vector2(100, 100), new Color(1, 1, 1, .06f));
                bg.rectTransform.pivot = new Vector2(0, 1);
                var b = bg.gameObject.AddComponent<Button>(); b.targetGraphic = bg; b.onClick.AddListener(() => { selected = idx; dirty = true; });
                var l = UiKit.Label(bg.transform, "", 13, UiKit.Ink, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-8, -8));
                slots.Add((bg, l));
            }
            var det = UiKit.Panel(p.transform, "Detalhe", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -72), new Vector2(370, 500), new Color(0, 0, 0, .3f));
            invDetail = UiKit.Label(det.transform, "", 16, UiKit.Ink, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-28, -28));
            invDetail.supportRichText = true;
            useBtn = UiKit.Btn(det.transform, "Usar", new Vector2(-90, -215), new Vector2(160, 44), () => { ExplorerNet.Local?.Use(selected); dirty = true; });
            dropBtn = UiKit.Btn(det.transform, "Deitar fora", new Vector2(90, -215), new Vector2(160, 44), () => { ExplorerNet.Local?.Drop(selected); selected = -1; dirty = true; }, false);
            detail = det.gameObject;
            // the workbench: same place as the detail panel, one row per recipe
            var bp = UiKit.Panel(p.transform, "Bancada", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -72), new Vector2(370, 500), new Color(.08f, .05f, .02f, .55f));
            bench = bp.gameObject;
            for (int i = 0; i < Crafting.All.Count; i++)
            {
                int idx = i;
                var row = UiKit.Panel(bp.transform, "Receita" + i, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -8 - i * 54), new Vector2(354, 50), new Color(1, 1, 1, .06f));
                var b = row.gameObject.AddComponent<Button>(); b.targetGraphic = row; b.onClick.AddListener(() => CraftAt(idx));
                var l = UiKit.Label(row.transform, "", 13, UiKit.Ink, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-16, -4));
                l.supportRichText = true;
                recipeRows.Add((row, l));
            }
            bench.SetActive(false);
            benchBtn = UiKit.Btn(p.transform, "Bancada", new Vector2(325, -290), new Vector2(220, 40), () => { benchOpen = !benchOpen; dirty = true; }, false);
            inv.SetActive(false);
        }

        void CraftAt(int i)
        {
            var me = ExplorerNet.Local; if (me == null || me.Inv == null || i < 0 || i >= Crafting.All.Count) return;
            var r = Crafting.All[i];
            if (Crafting.Craft(me.Inv, r, out var why)) { Hud.Toast($"Fabricaste: {r.Name}."); Sfx.Play(Sfx.Clip.Equip, me.transform.position, .6f, 1.2f); }
            else { Hud.Toast(why); Sfx.Play(Sfx.Clip.Click, me.transform.position, .5f); }
            dirty = true;
        }

        void RefreshInventory()
        {
            var me = ExplorerNet.Local; if (me == null || me.Inv == null) return;
            var inventory = me.Inv;
            bench.SetActive(benchOpen); detail.SetActive(!benchOpen);
            benchBtn.GetComponentInChildren<Text>().text = benchOpen ? "Ver objeto" : "Bancada (fabricar)";
            if (benchOpen)
                for (int i = 0; i < recipeRows.Count; i++)
                {
                    var r = Crafting.All[i]; bool ok = Crafting.CanCraft(inventory, r);
                    recipeRows[i].bg.color = ok ? new Color(.85f, .64f, .25f, .35f) : new Color(1, 1, 1, .05f);
                    recipeRows[i].label.text = $"<b>{r.Name}</b>\n<size=11>{Crafting.NeedsText(inventory, r)}</size>";
                }
            invTitle.text = $"Porão do pirata   ·   {inventory.Credits:N0} dobrões   ·   {inventory.Weight:0.0}/{inventory.MaxWeight:0} kg";
            for (int i = 0; i < slots.Count; i++)
            {
                var st = inventory.Slots[i]; var (bg, l) = slots[i];
                if (st.Empty) { l.text = ""; bg.color = new Color(1, 1, 1, i == selected ? .18f : .05f); continue; }
                var rc = ItemDb.RarityColor(st.Rarity);
                bg.color = new Color(rc.r * .35f, rc.g * .35f, rc.b * .35f, i == selected ? .95f : .6f);
                l.text = (i == inventory.Equipped || inventory.IsWorn(i) ? "▶ " : "") + st.Name + (st.Count > 1 ? $"\n×{st.Count}" : "");
                l.color = rc;
            }
            if (selected >= 0 && selected < inventory.Slots.Length && !inventory.Slots[selected].Empty)
            {
                var st = inventory.Slots[selected]; var d = st.Def; var rc = ColorUtility.ToHtmlStringRGB(ItemDb.RarityColor(st.Rarity));
                string body = $"<size=22><b><color=#{rc}>{st.Name}</color></b></size>\n{ItemDb.RarityLabel(st.Rarity)} · {d.Kind}\n\n";
                if (d.Kind == ItemKind.Blaster)
                {
                    var s = BlasterGen.Make(st.Seed);
                    body += $"{s.TypeLabel} da {s.Maker}\n\nDano {s.Damage:0}{(s.Pellets > 1 ? " ×" + s.Pellets : "")}{(s.Splash > 0 ? $" (explosão {s.Splash:0.0} m)" : "")}\nCadência {1 / s.Interval:0.0}/s{(s.Auto ? " automático" : "")}\nDano por segundo {s.Dps:0}\nAlcance {s.Range:0} m · Bolt {s.BoltSpeed:0} m/s\nCalor por tiro {s.HeatPerShot:0} · arrefece {s.CoolRate:0}/s\n\nValor {s.Value:N0} dobrões";
                    useBtn.GetComponentInChildren<Text>().text = selected == inventory.Equipped ? "Empunhado" : "Empunhar";
                }
                else if (d.Kind == ItemKind.Equipamento)
                {
                    var g = GearGen.Make(st.Seed);
                    body += $"{g.Slot}\n\n{g.Desc}\n\nValor {g.Value:N0} dobrões";
                    useBtn.GetComponentInChildren<Text>().text = inventory.IsWorn(selected) ? "Tirar" : "Vestir";
                }
                else
                {
                    body += d.Kind == ItemKind.Reliquia ? $"Relíquia de uma civilização desaparecida. Os colecionadores do porto pagam bem.\n\nValor {st.UnitValue:N0} dobrões" : $"{d.Desc}\n\nPeso {d.Weight:0.0} kg · Valor {st.UnitValue:N0} dobrões cada";
                    useBtn.GetComponentInChildren<Text>().text = d.Kind == ItemKind.Consumivel ? "Usar" : st.Id == ItemDb.MapaRasgado ? "Seguir o mapa" : "Examinar";
                }
                invDetail.text = body; useBtn.gameObject.SetActive(true); dropBtn.gameObject.SetActive(true);
            }
            else { invDetail.text = "Escolhe um objeto.\n\nRecursos e valiosos vendem-se no porto flutuante (V junto aos mercadores, em qualquer ponto do porto)."; useBtn.gameObject.SetActive(false); dropBtn.gameObject.SetActive(false); }
        }

        void BuildLore()
        {
            var full = new Vector2(.5f, .5f);
            var p = UiKit.Panel(root.transform, "Inscrição", full, full, new Vector2(0, 160), new Vector2(820, 220), new Color(.06f, .04f, .02f, .88f));
            lore = p.gameObject;
            loreTitle = UiKit.Label(p.transform, "", 26, UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -32), new Vector2(780, 36), FontStyle.Bold);
            loreText = UiKit.Label(p.transform, "", 19, UiKit.Ink, TextAnchor.UpperCenter, Vector2.zero, Vector2.one, new Vector2(0, -30), new Vector2(-60, -90), FontStyle.Italic);
            lore.SetActive(false);
        }

        // ---------- per frame ----------
        void Update()
        {
            var me = ExplorerNet.Local; var pirate = PirateNet.Local;
            bool show = me != null && pirate != null && me.Inv != null && Camera.main;
            root.SetActive(show);
            if (!show) { if (inv.activeSelf) ToggleInventory(false); return; }
            if (inv.activeSelf && dirty) { dirty = false; RefreshInventory(); }
            else if (dirty) dirty = false;

            var spec = me.Spec; bool armed = me.Drawn && pirate.HandsFree;
            weapon.SetActive(spec != null);
            if (spec != null)
            {
                weaponName.text = spec.Name; weaponName.color = ItemDb.RarityColor(spec.Rarity);
                weaponStats.text = me.Drawn ? $"{spec.TypeLabel} · {spec.Dps:0} dano/s · {spec.Range:0} m{(me.Overheated ? "  <color=#ff6a3a><b>SOBREAQUECIDO</b></color>" : "")}" : "No coldre (G para empunhar)";
                weaponStats.supportRichText = true;
                float h = me.Heat / 100f; heatFill.rectTransform.sizeDelta = new Vector2(400 * h, 10);
                heatFill.color = me.Overheated ? new Color(1f, .35f, .15f) : Color.Lerp(UiKit.Teal, new Color(1f, .6f, .2f), h);
            }
            int nades = me.Inv.Count(ItemDb.GranadaEter);
            purse.text = $"{me.Inv.Credits:N0} dobrões · {me.Inv.Weight:0}/{me.Inv.MaxWeight:0} kg · Tab porão · Q curar" + (nades > 0 ? $" · T granada ×{nades}" : "") + (me.Drawn ? "" : " · clique: sabre");

            bool aiming = ExplorerNet.LocalAiming;
            cross.enabled = armed && !inv.activeSelf; cross.fontSize = aiming ? 30 : 40; cross.color = aiming ? Color.white : new Color(1, 1, 1, .6f);
            cross.text = aiming ? "+" : "·";
            hitX.enabled = Time.time < hitUntil; hitX.color = hitKill ? new Color(1f, .4f, .3f) : Color.white; hitX.fontSize = hitKill ? 40 : 28;

            // creature under the crosshair
            var W = ExploreWorld.Instance; CreatureView tv = null;
            if (W != null && armed) tv = W.CreatureUnderCrosshair(120f);
            bool showT = tv != null;
            targetName.enabled = targetBack.enabled = targetBar.enabled = showT;
            if (showT)
            {
                targetName.text = tv.S.Name + (tv.S.Temper == Temper.Predador ? "  · predador" : tv.S.Temper == Temper.Territorial ? "  · territorial" : "");
                targetName.color = tv.S.Boss ? new Color(1f, .7f, .3f) : tv.S.Temper >= Temper.Territorial ? new Color(1f, .6f, .5f) : UiKit.Ink;
                targetBar.rectTransform.sizeDelta = new Vector2(220 * tv.Hp01, 6);
            }

            prompt.text = Prompt;
            if (pirate.OnPort && string.IsNullOrEmpty(Prompt)) prompt.text = "V — vender recursos e valiosos aos mercadores do porto";
            banner.enabled = bannerSub.enabled = Time.time < bannerUntil;
            if (banner.enabled) { float a = Mathf.Clamp01((bannerUntil - Time.time) / 1f); banner.color = new Color(UiKit.Brass2.r, UiKit.Brass2.g, UiKit.Brass2.b, a); bannerSub.color = new Color(1, 1, 1, a * .9f); }
            if (lore.activeSelf && (Time.time > loreUntil || (Time.time > loreUntil - 13.5f && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Escape))))) lore.SetActive(false);

            hurtA = Mathf.Max(0, hurtA - Time.deltaTime * .8f);
            float low = pirate.Health < 35 ? (35 - pirate.Health) / 35f * (.18f + Mathf.Sin(Time.time * 5) * .06f) : 0;
            hurt.color = new Color(.6f, .05f, .02f, Mathf.Max(hurtA, low));

            for (int i = feed.Count - 1; i >= 0; i--)
            {
                var (t, until) = feed[i];
                if (Time.time > until) { Destroy(t.gameObject); feed.RemoveAt(i); continue; }
                t.rectTransform.anchoredPosition = new Vector2(-240, 60 + (feed.Count - 1 - i) * 28);
                var c = t.color; c.a = Mathf.Clamp01(until - Time.time); t.color = c;
            }
            UpdateMarkers(W);
        }

        void UpdateMarkers(ExploreWorld W)
        {
            int used = 0; var cam = Camera.main;
            if (W != null && cam)
                foreach (var (world, label, col) in W.Markers())
                {
                    var sp = cam.WorldToScreenPoint(world); if (sp.z <= 0) continue;
                    if (used >= markers.Count) markers.Add(UiKit.Label(root.transform, "", 14, col, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(300, 40)));
                    var t = markers[used++]; t.enabled = true; t.text = label; t.color = col;
                    t.rectTransform.anchoredPosition = new Vector2(sp.x / canvas.scaleFactor, sp.y / canvas.scaleFactor);
                }
            for (int i = used; i < markers.Count; i++) markers[i].enabled = false;
        }
    }
}
