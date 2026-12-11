using System.Linq;
using UnityEditor;
using UnityEngine;
using SpaceGame.Audio;
using SpaceGame.Items;
using static SpaceGame.EditorTools.MagazineGunAssets;

namespace SpaceGame.EditorTools
{
    /// <summary>
    /// Builds the Frost Lance: the gun (model, glowing coils and vials, muzzle frost), its bolt,
    /// the dome of ice a locked body stands in and the two ways that ice ends (shatter, thaw), the
    /// item, icon, network registration and its place in the Nomad arena's weapon pool.
    /// Re-runnable; re-running REPLACES every prefab wholesale, so tuning belongs in the numbers
    /// below, not on the prefabs.
    /// </summary>
    public static class FrostLanceBuilder
    {
        private const string Tag = "FrostLance";
        private const string ModelPath = "Assets/Game/Art/Models/Items/frost_lance.fbx";
        private const string BubbleModelPath = "Assets/Game/Art/Models/Items/frost_bubble.fbx";
        public const string PrefabPath = "Assets/Game/Prefabs/Items/Artifacts/Gadgets/FrostLance.prefab";
        public const string BoltPath = "Assets/Game/Prefabs/Items/Artifacts/ArtifactResources/FrostBolt.prefab";
        public const string ItemPath = "Assets/Game/Resources/Items/Artifacts/FrostLance.asset";
        public const string BubblePath = "Assets/Game/Resources/Status/FrostBubble.prefab";
        public const string ShatterPath = "Assets/Game/Resources/Status/FrostShatter.prefab";
        public const string ThawPath = "Assets/Game/Resources/Status/FrostThaw.prefab";
        private const string GlowPath = MaterialDir + "/FrostLanceGlow.mat";
        private const string IcePath = MaterialDir + "/FrostBubbleIce.mat";

        private const string GlowSlot = "Mat_Emissive_Portal_Blue";
        private const string GlassSlot = "Mat_Glass_Dew_Clear";

        // Measured off the export (frost_lance_export.py): Marker_Muzzle, in the prefab's frame.
        private static readonly Vector3 MuzzleAt = new(0f, 0.048f, 0.372f);

        // Longest axis in the hand: a long gun on a 3 m body (true length 0.56 m).
        private const float HoldSize = 1f;

        // Five rounds; one back every 1.2 s after a second's rest; 1.8 s from empty. Three hits
        // lock, so a full magazine is one lock and a shatter with a round to spare.
        private const int Capacity = 5;
        private const float TrickleDelay = 1f;
        private const float TrickleSeconds = 1.2f;
        private const float ReloadSeconds = 1.8f;
        private const float RefireSeconds = 0.22f;
        private const float KickDistance = 0.03f;
        private const float KickDegrees = 9f;

        // The bolt: fast and straight, a hair thicker than a ray so a strafing target is fair game.
        private const float BoltSpeed = 38f;
        private const float BoltRadius = 0.12f;
        private const float BoltLifetime = 1.6f;

        private const float ArenaWeight = 3f;

        private static readonly Color IceSurface = new(0.55f, 0.85f, 1f, 1f);
        private static readonly Color IceGlow = new(0.35f, 1.1f, 2.4f, 1f);
        private static readonly Color IceWhite = new(0.9f, 0.97f, 1f, 1f);
        private static readonly Color IceBlue = new(0.35f, 0.72f, 1f, 1f);
        private static readonly Color Mist = new(0.82f, 0.92f, 1f, 1f);
        private static readonly Color DomeTint = new(0.7f, 0.9f, 1f, 0.3f);
        private static readonly Color DomeGlow = new(0.04f, 0.12f, 0.2f, 1f);

        [MenuItem("Tools/SpaceGame/Items/Build Frost Lance")]
        public static void Build()
        {
            GameObject model = LoadModel(ModelPath, Tag);
            GameObject bubbleModel = LoadModel(BubbleModelPath, Tag);
            if (model == null || bubbleModel == null || Spark == null || Smoke == null) return;

            Material glow = EnsureGlowMaterial(GlowPath, IceSurface, IceGlow);
            Material ice = EnsureIceMaterial(bubbleModel);

            SavePrefab(BubblePath, "FrostBubble", root => BuildDome(root, bubbleModel, ice));
            Mesh shard = model.transform.Find("Mesh_FrostLance_Crystal").GetComponent<MeshFilter>().sharedMesh;
            SavePrefab(ShatterPath, "FrostShatter", root => BuildShatter(root, shard, ice));
            SavePrefab(ThawPath, "FrostThaw", BuildThaw);
            GameObject bolt = SavePrefab(BoltPath, "FrostBolt", BuildBolt);
            GameObject prefab = SavePrefab(PrefabPath, "FrostLance",
                root => BuildGun(root, model, glow, bolt.GetComponent<FrostBolt>()));
            if (prefab == null) return;

            InventoryItem item = EnsureItem(ItemPath, "Frost Lance", prefab);
            RegisterNetworkPrefab(prefab);
            AddToArenaPool(item, ArenaWeight);
            AssetDatabase.SaveAssets();

            DrawIcon(item, Tag);
            AssetDatabase.SaveAssets();
            Verify(Tag, PrefabPath, ItemPath);
        }

        // ── The gun ──────────────────────────────────────────────────────────

        private static void BuildGun(GameObject root, GameObject model, Material glow, FrostBolt bolt)
        {
            GameObject body = PlaceModel(model, root.transform, "Model");
            Renderer[] glowing = Swap(body, GlowSlot, glow);

            Transform muzzle = Muzzle(root.transform, MuzzleAt);
            ParticleSystem frost = Particles(muzzle, "MuzzleFrost", Spark);
            PelletGunFxBuilder.Burst(frost, 14);
            PelletGunFxBuilder.Cone(frost, 18f, 0.01f);
            Shape(frost, new Vector2(0.12f, 0.25f), new Vector2(1.5f, 4f), new Vector2(0.015f, 0.04f));
            Fade(frost, IceWhite, IceBlue);
            Stretch(frost, 1.4f, 0.03f);

            Light flash = Flash(muzzle, IceBlue, 3f, 3f);

            AddItemBody(root, body.transform, HoldSize);

            var lance = root.AddComponent<FrostLanceArtifact>();
            Wire(lance, new GunWiring
            {
                Shot = bolt,
                Muzzle = muzzle,
                RefireSeconds = RefireSeconds,
                Capacity = Capacity,
                TrickleDelay = TrickleDelay,
                TrickleSeconds = TrickleSeconds,
                ReloadSeconds = ReloadSeconds,
                MuzzleBurst = frost,
                MuzzleFlash = flash,
                GlowParts = glowing,
                GlowMaterial = glow,
                Glow = IceGlow,
                KickPart = body.transform,
                KickDistance = KickDistance,
                KickDegrees = KickDegrees,
                FireSound = SfxId.WeaponEnergyFire,
            });

            Transform Part(string name) => body.GetComponentsInChildren<Transform>().First(t => t.name == name);
            SerializedFields.Edit(lance, so =>
            {
                SerializedFields.SetObjects(so, "vialCores",
                    Enumerable.Range(0, Capacity).Select(i => Part($"Mesh_FrostLance_VialCore{i}")).ToArray());
                SerializedFields.Set(so, "gauge", Part("Mesh_FrostLance_Gauge"));
                SerializedFields.Set(so, "crystal", Part("Mesh_FrostLance_Crystal"));
            });
        }

        // ── The bolt ─────────────────────────────────────────────────────────

        private static void BuildBolt(GameObject root)
        {
            ParticleSystem core = Particles(root.transform, "Core", Spark);
            ParticleSystem.MainModule coreMain = core.main;
            coreMain.loop = true;
            coreMain.playOnAwake = true;
            coreMain.simulationSpace = ParticleSystemSimulationSpace.Local;
            ParticleSystem.EmissionModule coreRate = core.emission;
            coreRate.rateOverTime = 60f;
            Shape(core, new Vector2(0.05f, 0.08f), Vector2.zero, new Vector2(0.24f, 0.32f));
            Fade(core, IceWhite, IceBlue);

            ParticleSystem trail = Particles(root.transform, "Trail", Spark);
            Trail(trail, 45f);
            Shape(trail, new Vector2(0.16f, 0.24f), Vector2.zero, new Vector2(0.07f, 0.1f));
            Fade(trail, IceWhite, IceBlue);
            ScaleOverLife(trail);

            ParticleSystem wisps = Particles(root.transform, "Wisps", Smoke);
            Trail(wisps, 8f);
            Shape(wisps, new Vector2(0.4f, 0.7f), new Vector2(0f, 0.2f), new Vector2(0.14f, 0.26f));
            Fade(wisps, Mist, Mist, 0.35f);

            var lightHolder = new GameObject("Light");
            lightHolder.transform.SetParent(root.transform, false);
            var light = lightHolder.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = IceBlue;
            light.range = 3f;
            light.intensity = 2.5f;
            light.shadows = LightShadows.None;

            ParticleSystem impact = Particles(root.transform, "Impact", Spark);
            PelletGunFxBuilder.Burst(impact, 16);
            PelletGunFxBuilder.Cone(impact, 55f, 0.02f);
            Shape(impact, new Vector2(0.3f, 0.6f), new Vector2(2f, 5f), new Vector2(0.02f, 0.05f), gravity: 1f);
            Fade(impact, IceWhite, IceBlue);
            Stretch(impact, 1.6f, 0.03f);

            ParticleSystem puff = Particles(impact.transform, "Puff", Smoke);
            PelletGunFxBuilder.Burst(puff, 5);
            Sphere(puff, 0.06f);
            Shape(puff, new Vector2(0.3f, 0.5f), new Vector2(0.2f, 0.6f), new Vector2(0.2f, 0.35f));
            Fade(puff, Mist, Mist, 0.5f);

            var bolt = root.AddComponent<FrostBolt>();
            SerializedFields.Edit(bolt, so =>
            {
                SerializedFields.SetFloat(so, "speed", BoltSpeed);
                SerializedFields.SetFloat(so, "hitRadius", BoltRadius);
                SerializedFields.SetFloat(so, "lifetime", BoltLifetime);
                SerializedFields.SetObjects(so, "lingering", new[] { trail, wisps });
                SerializedFields.Set(so, "impact", impact);
            });
        }

        // ── The ice ──────────────────────────────────────────────────────────

        /// <summary>The imported clear glass, tinted ice blue and faintly lit from inside so it reads at a distance.</summary>
        private static Material EnsureIceMaterial(GameObject bubbleModel)
        {
            Material glass = Imported(bubbleModel, GlassSlot);
            Material ice = EnsureMaterial(IcePath, () => new Material(glass));
            ice.SetColor("_BaseColor", DomeTint);
            ice.SetFloat("_Smoothness", 0.95f);
            ice.SetColor("_EmissionColor", DomeGlow);
            ice.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(ice);
            return ice;
        }

        /// <summary>The dome, its pivot at the middle of its foot: FrostBubbleShell stands it on the ground under the body.</summary>
        private static void BuildDome(GameObject root, GameObject bubbleModel, Material ice)
        {
            GameObject dome = PlaceModel(bubbleModel, root.transform, "Model");
            Swap(dome, GlassSlot, ice);
            Seat(dome, new Vector3(0.5f, 0f, 0.5f));
        }

        /// <summary>Shards of ice flung out with a glitter and a puff: the ice was struck. Authored at one metre.</summary>
        private static void BuildShatter(GameObject root, Mesh shard, Material ice)
        {
            ParticleSystem glints = Particles(root.transform, "Glints", Spark);
            StandAlone(glints);
            PelletGunFxBuilder.Burst(glints, 60);
            Sphere(glints, 0.35f, 0.2f);
            Shape(glints, new Vector2(0.6f, 1.4f), new Vector2(1f, 2.6f), new Vector2(0.012f, 0.035f), gravity: 0.8f);
            Fade(glints, IceWhite, IceBlue);
            Stretch(glints, 1.8f, 0.04f);

            // The lance's own crystal, as tumbling chunks of the dome. A mesh particle's size
            // multiplies the mesh, so the sizes are in shard-lengths of a one-metre burst.
            ParticleSystem shards = Particles(glints.transform, "Shards", ice, ParticleSystemRenderMode.Mesh);
            Riding(shards);
            shards.GetComponent<ParticleSystemRenderer>().mesh = shard;
            float perMetre = 1f / Mathf.Max(shard.bounds.size.x, shard.bounds.size.y, shard.bounds.size.z, 1e-6f);
            PelletGunFxBuilder.Burst(shards, 18);
            Sphere(shards, 0.3f, 0.3f);
            Shape(shards, new Vector2(0.5f, 1f), new Vector2(0.6f, 1.6f), new Vector2(0.08f, 0.2f) * perMetre, gravity: 1.2f);
            Tumble(shards);
            ScaleOverLife(shards, 0.4f);

            ParticleSystem puff = Particles(glints.transform, "Puff", Smoke);
            Riding(puff);
            PelletGunFxBuilder.Burst(puff, 8);
            Sphere(puff, 0.3f);
            Shape(puff, new Vector2(0.6f, 1.1f), new Vector2(0.1f, 0.4f), new Vector2(0.3f, 0.5f));
            Fade(puff, Mist, Mist, 0.45f);
        }

        /// <summary>A slow cold mist and a few drips: the ice ran out on its own. Authored at one metre.</summary>
        private static void BuildThaw(GameObject root)
        {
            ParticleSystem mist = Particles(root.transform, "Mist", Smoke);
            StandAlone(mist);
            PelletGunFxBuilder.Burst(mist, 14);
            Sphere(mist, 0.35f);
            Shape(mist, new Vector2(1.2f, 1.8f), new Vector2(0.05f, 0.2f), new Vector2(0.25f, 0.5f), gravity: -0.02f);
            Fade(mist, Mist, Mist, 0.5f);

            ParticleSystem drips = Particles(mist.transform, "Drips", Spark);
            Riding(drips);
            PelletGunFxBuilder.Burst(drips, 10);
            Sphere(drips, 0.3f, 0.1f);
            Shape(drips, new Vector2(0.5f, 0.9f), Vector2.zero, new Vector2(0.01f, 0.02f), gravity: 1f);
            Fade(drips, IceWhite, IceBlue, 0.8f);
        }
    }
}
