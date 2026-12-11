using System;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using SpaceGame.Audio;
using SpaceGame.Core;
using SpaceGame.Core.Persistence;
using SpaceGame.Items;
using Object = UnityEngine.Object;

namespace SpaceGame.EditorTools
{
    /// <summary>
    /// What the two <see cref="MagazineGun"/> builders share: the model, its glowing material,
    /// the pickup/save/network body every held item needs, the gun's own wiring, and the item
    /// asset, network registration, arena pool entry and icon that follow it. Each builder keeps
    /// its own numbers and its own effects; this keeps the parts they have in common.
    /// </summary>
    public static class MagazineGunAssets
    {
        public const string MaterialDir = "Assets/Game/Art/Materials/Items";
        private const string NetworkPrefabsPath = "Assets/Game/ScriptableObjects/Networking/DefaultNetworkPrefabs.asset";
        private const string ArenaWeaponsPath = "Assets/Game/ScriptableObjects/Arena/NomadArenaWeapons.asset";
        private const string SparkPath = "Assets/Game/Art/Materials/Weapons/LaserSpark.mat";
        private const string SmokePath = "Assets/Game/Art/Materials/Weapons/LaserSmoke.mat";

        /// <summary>Additive, tinted by particle colour: sparks, glints, cores.</summary>
        public static Material Spark => AssetDatabase.LoadAssetAtPath<Material>(SparkPath);

        /// <summary>Soft alpha-blended puffs, tinted by particle colour: mist, vapour.</summary>
        public static Material Smoke => AssetDatabase.LoadAssetAtPath<Material>(SmokePath);

        /// <summary>Everything one gun's prefab hands to <see cref="MagazineGun"/>.</summary>
        public struct GunWiring
        {
            public StraightShot Shot;
            public Transform Muzzle;
            public float RefireSeconds;
            public int Capacity;
            public float TrickleDelay;
            public float TrickleSeconds;
            public float ReloadSeconds;
            public ParticleSystem MuzzleBurst;
            public Light MuzzleFlash;
            public Renderer[] GlowParts;
            public Material GlowMaterial;
            public Color Glow;
            public Transform KickPart;
            public float KickDistance;
            public float KickDegrees;
            public SfxId FireSound;
        }

        // ── Models and materials ─────────────────────────────────────────────

        public static GameObject LoadModel(string path, string logTag)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null) Debug.LogError($"[{logTag}] No model at {path}. Run its _export.py first.");
            return model;
        }

        public static GameObject PlaceModel(GameObject model, Transform parent, string name)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.name = name;
            instance.transform.SetParent(parent, false);
            return instance;
        }

        /// <summary>
        /// Move <paramref name="model"/> inside its parent so the point of its rendered bounds at
        /// <paramref name="anchor"/> (0..1 on each axis) sits on the parent's origin — the bottom
        /// centre of a dome, the centre of a sphere — whatever pivot the export left it with.
        /// </summary>
        public static void Seat(GameObject model, Vector3 anchor)
        {
            Renderer[] parts = model.GetComponentsInChildren<Renderer>();
            if (parts.Length == 0) return;

            Bounds bounds = parts[0].bounds;
            foreach (Renderer part in parts) bounds.Encapsulate(part.bounds);

            Vector3 point = bounds.min + Vector3.Scale(bounds.size, anchor);
            Transform parent = model.transform.parent;
            Vector3 offset = parent != null ? parent.InverseTransformPoint(point) : point;
            model.transform.localPosition -= offset;
        }

        /// <summary>
        /// Lit and lit from within: the palette's flat emissive swatch has its emission off, so a
        /// part meant to glow and pulse gets this instead, with the emission keyword on for the
        /// gun's property block to drive.
        /// </summary>
        public static Material EnsureGlowMaterial(string path, Color surface, Color emission)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Material material = EnsureMaterial(path, () => new Material(lit));
            material.shader = lit;
            material.SetColor("_BaseColor", surface);
            material.SetFloat("_Smoothness", 0.7f);
            material.SetColor("_EmissionColor", emission);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>The material at <paramref name="path"/>, created by <paramref name="create"/> the first time.</summary>
        public static Material EnsureMaterial(string path, Func<Material> create)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            material = create();
            material.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// Every slot under <paramref name="root"/> drawn with the imported material called
        /// <paramref name="slotName"/>, redrawn with <paramref name="to"/>. Returns the renderers
        /// that had one.
        /// </summary>
        public static Renderer[] Swap(GameObject root, string slotName, Material to)
        {
            return root.GetComponentsInChildren<Renderer>()
                .Where(part =>
                {
                    Material[] slots = part.sharedMaterials;
                    bool any = false;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] == null || slots[i].name != slotName) continue;
                        slots[i] = to;
                        any = true;
                    }

                    if (any) part.sharedMaterials = slots;
                    return any;
                })
                .ToArray();
        }

        /// <summary>The first imported material under <paramref name="root"/> called <paramref name="slotName"/>.</summary>
        public static Material Imported(GameObject root, string slotName) =>
            root.GetComponentsInChildren<Renderer>(true)
                .SelectMany(part => part.sharedMaterials)
                .FirstOrDefault(slot => slot != null && slot.name == slotName);

        // ── The held item ────────────────────────────────────────────────────

        /// <summary>
        /// The components every held item carries: networked, picked up, lying in the world,
        /// saved where it lies, and gripped one-handed at the model's origin.
        /// </summary>
        public static void AddItemBody(GameObject root, Transform sizeReference, float holdSize)
        {
            var grip = new GameObject("GripPoint").transform;
            grip.SetParent(root.transform, false);

            var netObject = root.AddComponent<NetworkObject>();
            netObject.SynchronizeTransform = true;
            root.AddComponent(typeof(ItemGrip).Assembly.GetType("SpaceGame.Items.PickupableItem"));
            ItemWorldPresence.Apply(root);
            root.AddComponent<NetRelay>();
            root.AddComponent<SaveableEntity>();
            root.AddComponent<TransformSaveable>();

            var itemGrip = root.AddComponent<ItemGrip>();
            SerializedFields.Edit(itemGrip, so =>
            {
                SerializedFields.Set(so, "gripPoint", grip);
                SerializedFields.SetFloat(so, "holdSize", holdSize);
                SerializedFields.Set(so, "sizeReference", sizeReference);
                SerializedFields.SetEnumByName(so, "holdStyle", nameof(ItemGrip.HoldStyle.OneHanded));
            });
        }

        public static Transform Muzzle(Transform root, Vector3 at)
        {
            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(root, false);
            muzzle.localPosition = at;
            return muzzle;
        }

        public static Light Flash(Transform muzzle, Color colour, float range, float intensity)
        {
            var holder = new GameObject("MuzzleFlash");
            holder.transform.SetParent(muzzle, false);
            var light = holder.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = colour;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.enabled = false;
            return light;
        }

        public static void Wire(MagazineGun gun, GunWiring wiring)
        {
            SerializedFields.Edit(gun, so =>
            {
                SerializedFields.Set(so, "shotPrefab", wiring.Shot);
                SerializedFields.Set(so, "muzzle", wiring.Muzzle);
                SerializedFields.SetFloat(so, "refireSeconds", wiring.RefireSeconds);
                SerializedFields.SetInt(so, "magazine.capacity", wiring.Capacity);
                SerializedFields.SetFloat(so, "magazine.trickleDelay", wiring.TrickleDelay);
                SerializedFields.SetFloat(so, "magazine.trickleSeconds", wiring.TrickleSeconds);
                SerializedFields.SetFloat(so, "magazine.reloadSeconds", wiring.ReloadSeconds);
                SerializedFields.Set(so, "muzzleBurst", wiring.MuzzleBurst);
                SerializedFields.Set(so, "muzzleFlash", wiring.MuzzleFlash);
                SerializedFields.SetObjects(so, "glowParts", wiring.GlowParts);
                SerializedFields.Set(so, "glowMaterial", wiring.GlowMaterial);
                SerializedFields.SetColor(so, "glow", wiring.Glow);
                SerializedFields.Set(so, "kickPart", wiring.KickPart);
                SerializedFields.SetFloat(so, "kickDistance", wiring.KickDistance);
                SerializedFields.SetFloat(so, "kickDegrees", wiring.KickDegrees);
                SerializedFields.SetEnumByName(so, "fireSound", wiring.FireSound.ToString());
                SerializedFields.SetInt(so, "maxUses", -1);
            });
        }

        // ── Prefabs ──────────────────────────────────────────────────────────

        /// <summary>Build a scratch root with <paramref name="build"/>, save it as a prefab, and throw the scratch away.</summary>
        public static GameObject SavePrefab(string path, string name, Action<GameObject> build)
        {
            var root = new GameObject(name);
            try
            {
                build(root);
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                if (prefab == null) Debug.LogError($"[MagazineGun] Saving {path} failed.");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ── Particles ────────────────────────────────────────────────────────

        /// <summary>A stopped, non-looping, world-space system with nothing emitting yet.</summary>
        public static ParticleSystem Particles(Transform parent, string name, Material material,
                                               ParticleSystemRenderMode mode = ParticleSystemRenderMode.Billboard)
        {
            ParticleSystem system = PelletGunFxBuilder.NewSystem(parent, name);
            PelletGunFxBuilder.ConfigureRenderer(system.GetComponent<ParticleSystemRenderer>(), material, mode);
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        public static void Shape(ParticleSystem system, Vector2 lifetime, Vector2 speed, Vector2 size,
                                 float gravity = 0f, int maxParticles = 200)
        {
            ParticleSystem.MainModule main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.gravityModifier = gravity;
            main.maxParticles = maxParticles;
        }

        /// <summary>Colour from <paramref name="from"/> to <paramref name="to"/> while fading out from <paramref name="alpha"/>.</summary>
        public static void Fade(ParticleSystem system, Color from, Color to, float alpha = 1f)
        {
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(PelletGunFxBuilder.Ramp(
                new[] { (from, 0f), (to, 1f) },
                new[] { (alpha, 0f), (alpha * 0.8f, 0.5f), (0f, 1f) }));
        }

        /// <summary>Size runs linearly from the start size to <paramref name="end"/> times it over each particle's life.</summary>
        public static void ScaleOverLife(ParticleSystem system, float end = 0f)
        {
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, end));
        }

        public static void Sphere(ParticleSystem system, float radius, float shell = 1f)
        {
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
            shape.radiusThickness = shell;
        }

        public static void Stretch(ParticleSystem system, float lengthScale, float velocityScale)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = lengthScale;
            renderer.velocityScale = velocityScale;
        }

        /// <summary>A trail laid along the flight: emits by distance, loops while it flies.</summary>
        public static void Trail(ParticleSystem system, float perMetre)
        {
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = true;
            emission.rateOverDistance = perMetre;
        }

        /// <summary>
        /// A burst left in the world on its own: plays when spawned, simulates in its own scaled
        /// space so a bigger body gets a bigger burst, and destroys itself when done.
        /// </summary>
        public static void StandAlone(ParticleSystem system)
        {
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.stopAction = ParticleSystemStopAction.Destroy;
        }

        /// <summary>A system inside a <see cref="StandAlone"/> burst: plays with it, in its scaled space, and goes when it goes.</summary>
        public static void Riding(ParticleSystem system)
        {
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
        }

        /// <summary>Random 3D orientation at birth, and a spin while it flies: chunks, not sprites.</summary>
        public static void Tumble(ParticleSystem system, float degreesPerSecond = 360f)
        {
            ParticleSystem.MainModule main = system.main;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);

            ParticleSystem.RotationOverLifetimeModule spin = system.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            float radians = degreesPerSecond * Mathf.Deg2Rad;
            spin.x = new ParticleSystem.MinMaxCurve(-radians, radians);
            spin.y = new ParticleSystem.MinMaxCurve(-radians, radians);
            spin.z = new ParticleSystem.MinMaxCurve(-radians, radians);
        }

        // ── The item, the network, the arena ─────────────────────────────────

        public static InventoryItem EnsureItem(string path, string itemName, GameObject prefab)
        {
            var item = AssetDatabase.LoadAssetAtPath<InventoryItem>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<InventoryItem>();
                AssetDatabase.CreateAsset(item, path);
            }

            item.itemName = itemName;
            item.itemPrefab = prefab;
            item.menacing = true;
            EditorUtility.SetDirty(item);

            Component pickup = prefab.GetComponents<Component>().First(c => c != null && c.GetType().Name == "PickupableItem");
            SerializedFields.Edit(pickup, so => SerializedFields.Set(so, "item", item));
            PrefabUtility.SavePrefabAsset(prefab);
            return item;
        }

        public static void RegisterNetworkPrefab(GameObject prefab)
        {
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(NetworkPrefabsPath);
            if (list == null)
            {
                Debug.LogError($"[MagazineGun] No network prefab list at {NetworkPrefabsPath}.");
                return;
            }

            if (list.Contains(prefab)) return;
            list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
        }

        /// <summary>Put <paramref name="item"/> on the Nomad arena's weapon pads, once, at <paramref name="weight"/>.</summary>
        public static void AddToArenaPool(InventoryItem item, float weight)
        {
            var table = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ArenaWeaponsPath);
            if (table == null)
            {
                Debug.LogError($"[MagazineGun] No arena weapon table at {ArenaWeaponsPath}.");
                return;
            }

            var so = new SerializedObject(table);
            SerializedProperty entries = so.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("item").objectReferenceValue == item) return;

            entries.arraySize++;
            SerializedProperty entry = entries.GetArrayElementAtIndex(entries.arraySize - 1);
            entry.FindPropertyRelative("item").objectReferenceValue = item;
            entry.FindPropertyRelative("weight").floatValue = weight;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// The icon: created the first time, then drawn again over itself — the first render after
        /// an import is Unity's placeholder and comes out blank.
        /// </summary>
        public static void DrawIcon(InventoryItem item, string logTag)
        {
            bool drawn = (item.icon != null || BatchIconGenerator.CreateFor(item, out _)) &&
                         BatchIconGenerator.GenerateFor(item, out _);
            if (!drawn) Debug.LogWarning($"[{logTag}] The icon could not be drawn.");
        }

        /// <summary>One line saying the item came out whole, or what is missing.</summary>
        public static void Verify(string logTag, string prefabPath, string itemPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var item = AssetDatabase.LoadAssetAtPath<InventoryItem>(itemPath);
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(NetworkPrefabsPath);
            var table = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(ArenaWeaponsPath))
                .FindProperty("entries");

            string problem =
                prefab == null ? "no prefab" :
                prefab.GetComponent<NetworkObject>().PrefabIdHash == 0 ? "the NetworkObject hash is 0" :
                item == null || item.itemPrefab != prefab ? "the item does not point at the prefab" :
                list == null || !list.Contains(prefab) ? "not in the network prefab list" :
                !Enumerable.Range(0, table.arraySize).Any(i =>
                    table.GetArrayElementAtIndex(i).FindPropertyRelative("item").objectReferenceValue == item) ? "not in the arena pool" :
                item.icon == null ? "no icon" : null;

            if (problem != null) Debug.LogError($"[{logTag}] {problem}.");
            else Debug.Log($"[{logTag}] Built {prefabPath}, {itemPath}; registered; in the arena pool.");
        }
    }
}
