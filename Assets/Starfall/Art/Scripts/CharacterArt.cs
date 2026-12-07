// Animated character built from the art models (shared Quaternius "Universal" skeleton, CC0).
// Plays clips from Resources/StarfallArt/Characters/Anims with the Playables API, so no Animator Controller
// asset is needed. Gameplay drives it with Speed/Grounded/Aiming or calls Play("Pistol_Shoot") for one-shots.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Starfall.Art
{
    public sealed class CharacterArt : MonoBehaviour
    {
        static Dictionary<string, AnimationClip> clips;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly List<string> names = new();
        readonly List<float> weights = new();
        int current = -1;
        float oneShotLeft;

        /// <summary>Horizontal speed in m/s (picks idle, walk, jog or sprint).</summary>
        public float Speed;
        public bool Grounded = true;
        public bool Aiming;          // pistol idle/aim pose
        public bool Swimming;
        public bool Seated;          // at the helm
        public Transform RightHand { get; private set; }
        public Transform LeftHand { get; private set; }
        public Transform Head { get; private set; }

        public static Dictionary<string, AnimationClip> Clips
        {
            get
            {
                if (clips != null) return clips;
                clips = new Dictionary<string, AnimationClip>();
                foreach (var c in Resources.LoadAll<AnimationClip>(ArtLibrary.Root + "Characters/Anims"))
                {
                    string n = c.name; int bar = n.LastIndexOf('|'); if (bar >= 0) n = n.Substring(bar + 1);
                    if (n.StartsWith("__preview__")) continue;
                    clips[n] = c;
                }
                return clips;
            }
        }

        public void Init()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "hand_r") RightHand = t;
                else if (t.name == "hand_l") LeftHand = t;
                else if (t.name == "Head") Head = t;
            }
            // clips (Anims.fbx) are rooted at the armature ("root/pelvis/..."), while a character's armature sits
            // under the model root next to its meshes, so the Animator lives on the Armature child.
            var rig = AnimRoot(transform);
            if (rig != transform) { var top = GetComponent<Animator>(); if (top) top.enabled = false; }
            var anim = rig.GetComponent<Animator>();
            if (!anim) anim = rig.gameObject.AddComponent<Animator>();
            anim.avatar = null;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // skinned meshes are siblings of the rig, so visibility culling would freeze it
            graph = PlayableGraph.Create(name + " anim");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "out", anim);
            var all = Clips;
            mixer = AnimationMixerPlayable.Create(graph, all.Count);
            int i = 0;
            foreach (var kv in all)
            {
                var p = AnimationClipPlayable.Create(graph, kv.Value);
                p.SetApplyFootIK(false);
                graph.Connect(p, 0, mixer, i);
                mixer.SetInputWeight(i, 0);
                names.Add(kv.Key); weights.Add(0); i++;
            }
            output.SetSourcePlayable(mixer);
            graph.Play();
            Play("Idle_Loop", 0);
        }

        /// <summary>The transform clip paths are relative to: the "Armature" child when present.</summary>
        public static Transform AnimRoot(Transform model)
        {
            var a = model.Find("Armature");
            return a ? a : model;
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        int Index(string clip) => names.IndexOf(clip);

        /// <summary>Cross-fade to a clip by name (e.g. "Sword_Attack", "Pistol_Shoot", "Interact", "Death01").</summary>
        public void Play(string clip, float fade = .2f, bool oneShot = false)
        {
            int k = Index(clip);
            if (k < 0) return;
            if (k != current || oneShot) mixer.GetInput(k).SetTime(0);
            current = k; fadeTime = Mathf.Max(.01f, fade);
            if (fade <= .01f) Snap();
            if (oneShot) { oneShotLeft = Clips[clip].length - fade; }
        }
        float fadeTime = .2f;

        // jump straight to the current clip (no bind/T-pose frames while weights fade in, even at timeScale 0)
        void Snap()
        {
            for (int i = 0; i < weights.Count; i++) { weights[i] = i == current ? 1 : 0; mixer.SetInputWeight(i, weights[i]); }
            if (graph.IsValid()) graph.Evaluate(0);
        }

        string Pick()
        {
            if (Seated) return "Driving_Loop";
            if (Swimming) return Speed > .5f ? "Swim_Fwd_Loop" : "Swim_Idle_Loop";
            if (!Grounded) return "Jump_Loop";
            if (Aiming) return "Pistol_Idle_Loop";
            if (Speed < .2f) return "Idle_Loop";
            if (Speed < 2.4f) return "Walk_Loop";
            if (Speed < 5.2f) return "Jog_Fwd_Loop";
            return "Sprint_Loop";
        }

        void Update()
        {
            if (!graph.IsValid()) return;
            if (oneShotLeft > 0) oneShotLeft -= Time.deltaTime;
            else
            {
                int k = Index(Pick());
                if (k >= 0 && k != current) { current = k; fadeTime = .2f; }
                // locomotion clips play a little faster when running harder
                if (k >= 0)
                {
                    string n = names[k];
                    float rate = n == "Walk_Loop" ? Mathf.Clamp(Speed / 1.6f, .6f, 1.5f) : n == "Jog_Fwd_Loop" ? Mathf.Clamp(Speed / 4f, .7f, 1.4f) : n == "Sprint_Loop" ? Mathf.Clamp(Speed / 6.5f, .8f, 1.4f) : 1f;
                    mixer.GetInput(k).SetSpeed(rate);
                }
            }
            // unscaled so a paused game (timeScale 0, photo mode, menus) still finishes the blend instead of freezing mid-way
            float step = Time.unscaledDeltaTime / fadeTime;
            float total = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], i == current ? 1 : 0, step);
                total += weights[i];
            }
            for (int i = 0; i < weights.Count; i++) mixer.SetInputWeight(i, total > 0 ? weights[i] / total : 0);
        }

        /// <summary>Parent a held item (weapon) to the right hand socket.</summary>
        public void Hold(GameObject item, Vector3 localPos = default, Vector3 localEuler = default)
        {
            if (RightHand == null || item == null) return;
            item.transform.SetParent(RightHand, false);
            item.transform.localPosition = localPos;
            item.transform.localRotation = Quaternion.Euler(localEuler);
        }
    }
}
