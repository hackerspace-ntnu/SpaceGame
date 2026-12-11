using System.Linq;
using UnityEditor;
using UnityEngine;
using SpaceGame.Audio;
using SpaceGame.Items;
using static SpaceGame.EditorTools.MagazineGunAssets;

namespace SpaceGame.EditorTools
{
    /// <summary>
    /// Builds the Gravity Revolver: the gun (model, violet glow, indexing drum), its drifting
    /// bubble shot, the soap film a floating body rides up in and the pop when it bursts, the item,
    /// icon, network registration and its place in the Nomad arena's weapon pool. Re-runnable;
    /// re-running REPLACES every prefab wholesale, so tuning belongs in the numbers below.
    /// </summary>
    public static class GravityRevolverBuilder
    {
        private const string Tag = "GravityRevolver";
        private const string ModelPath = "Assets/Game/Art/Models/Items/gravity_revolver.fbx";
        private const string BubbleModelPath = "Assets/Game/Art/Models/Items/gravity_bubble.fbx";
        private const string StasisPath = "Assets/Game/Resources/Status/StasisShell.mat";
        public const string PrefabPath = "Assets/Game/Prefabs/Items/Artifacts/Gadgets/GravityRevolver.prefab";
        public const string ShotPath = "Assets/Game/Prefabs/Items/Artifacts/ArtifactResources/GravityShot.prefab";
        public const string ItemPath = "Assets/Game/Resources/Items/Artifacts/GravityRevolver.asset";
        public const string BubblePath = "Assets/Game/Resources/Status/GravityBubble.prefab";
        public const string PopPath = "Assets/Game/Resources/Status/GravityPop.prefab";
        private const string GlowPath = MaterialDir + "/GravityRevolverGlow.mat";
        private const string FilmPath = MaterialDir + "/GravityBubbleFilm.mat";

        private const string GlowSlot = "Mat_Emissive_Arcane_Violet";
        private const string GlassSlot = "Mat_Glass_Dew_Clear";

        // Measured off the export (gravity_revolver_export.py): Marker_Muzzle, in the prefab's frame.
        private static readonly Vector3 MuzzleAt = new(0f, 0.09f, 0.222f);

        // Longest axis in the hand: a sidearm on a 3 m body (true length 0.30 m).
        private const float HoldSize = 0.7f;

        // Six in the drum, no trickle: empty it and it reloads all at once. Slow to fire, because
        // each round decides a fight on its own.
        private const int Capacity = 6;
        private const float ReloadSeconds = 1.1f;
        private const float RefireSeconds = 0.38f;
        private const float KickDistance = 0.035f;
        private const float KickDegrees = 16f;

        // The shot: slow enough to see coming and step out of, fat enough to land on a body.
        private const float ShotSpeed = 16f;
        private const float ShotRadius = 0.3f;
        private const float ShotLifetime = 2.6f;
        private const float ShotDiameter = 0.35f;

        private const float ArenaWeight = 3f;

        private static readonly Color VioletSurface = new(0.55f, 0.3f, 1f, 1f);
        private static readonly Color VioletGlow = new(0.6f, 0.2f, 1.4f, 1f);
        private static readonly Color Violet = new(0.66f, 0.38f, 1f, 1f);
        private static readonly Color Pink = new(1f, 0.55f, 0.95f, 1f);
        private static readonly Color FilmColour = new(0.9f, 0.32f, 2f, 1f);

        [MenuItem("Tools/SpaceGame/Items/Build Gravity Revolver")]
        public static void Build()
        {
            GameObject model = LoadModel(ModelPath, Tag);
            GameObject bubbleModel = LoadModel(BubbleModelPath, Tag);
            var stasis = AssetDatabase.LoadAssetAtPath<Material>(StasisPath);
            if (model == null || bubbleModel == null || Spark == null || Smoke == null) return;
            if (stasis == null)
            {
                Debug.LogError($"[{Tag}] No stasis shell material at {StasisPath} to make the film from.");
                return;
            }

            Material glow = EnsureGlowMaterial(GlowPath, VioletSurface, VioletGlow);
            Material film = EnsureFilmMaterial(stasis);

            SavePrefab(BubblePath, "GravityBubble", root => BuildFilm(root, bubbleModel, film));
            SavePrefab(PopPath, "GravityPop", BuildPop);
            GameObject shot = SavePrefab(ShotPath, "GravityShot", root => BuildShot(root, bubbleModel, film));
            GameObject prefab = SavePrefab(PrefabPath, "GravityRevolver",
                root => BuildGun(root, model, glow, shot.GetComponent<GravityShot>()));
            if (prefab == null) return;

            InventoryItem item = EnsureItem(ItemPath, "Gravity Revolver", prefab);
            RegisterNetworkPrefab(prefab);
            AddToArenaPool(item, ArenaWeight);
            AssetDatabase.SaveAssets();

            DrawIcon(item, Tag);
            AssetDatabase.SaveAssets();
            Verify(Tag, PrefabPath, ItemPath);
        }

        // ── The gun ──────────────────────────────────────────────────────────

        private static void BuildGun(GameObject root, GameObject model, Material glow, GravityShot shot)
        {
            GameObject body = PlaceModel(model, root.transform, "Model");
            Renderer[] glowing = Swap(body, GlowSlot, glow);

            Transform muzzle = Muzzle(root.transform, MuzzleAt);
            ParticleSystem ring = Particles(muzzle, "MuzzleRing", Spark);
            PelletGunFxBuilder.Burst(ring, 18);
            ParticleSystem.ShapeModule shape = ring.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.02f;
            shape.radiusThickness = 0f;
            Shape(ring, new Vector2(0.15f, 0.25f), new Vector2(0.6f, 1.2f), new Vector2(0.015f, 0.03f));
            Fade(ring, Pink, Violet);

            Light flash = Flash(muzzle, Violet, 2.5f, 3f);

            AddItemBody(root, body.transform, HoldSize);

            var revolver = root.AddComponent<GravityRevolverArtifact>();
            Wire(revolver, new GunWiring
            {
                Shot = shot,
                Muzzle = muzzle,
                RefireSeconds = RefireSeconds,
                Capacity = Capacity,
                TrickleDelay = 0f,
                TrickleSeconds = 0f,
                ReloadSeconds = ReloadSeconds,
                MuzzleBurst = ring,
                MuzzleFlash = flash,
                GlowParts = glowing,
                GlowMaterial = glow,
                Glow = VioletGlow,
                KickPart = body.transform,
                KickDistance = KickDistance,
                KickDegrees = KickDegrees,
                FireSound = SfxId.WeaponGunFire,
            });

            Transform drum = body.GetComponentsInChildren<Transform>().First(t => t.name == "Mesh_GravityRevolver_Drum");
            SerializedFields.Edit(revolver, so => SerializedFields.Set(so, "drum", drum));
        }

        // ── The shot ─────────────────────────────────────────────────────────

        private static void BuildShot(GameObject root, GameObject bubbleModel, Material film)
        {
            // The bubble's own model, small: the holder is what GravityShot wobbles.
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            GameObject bubble = PlaceModel(bubbleModel, visual, "Bubble");
            Swap(bubble, GlassSlot, film);
            Seat(bubble, Vector3.one * 0.5f);
            Bounds native = bubble.GetComponentInChildren<Renderer>().bounds;
            visual.localScale = Vector3.one * (ShotDiameter / Mathf.Max(native.size.x, native.size.y, native.size.z));
            foreach (Renderer part in bubble.GetComponentsInChildren<Renderer>())
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ParticleSystem core = Particles(visual, "Core", Spark);
            ParticleSystem.MainModule coreMain = core.main;
            coreMain.loop = true;
            coreMain.playOnAwake = true;
            coreMain.simulationSpace = ParticleSystemSimulationSpace.Local;
            ParticleSystem.EmissionModule coreRate = core.emission;
            coreRate.rateOverTime = 30f;
            Shape(core, new Vector2(0.1f, 0.16f), Vector2.zero, new Vector2(0.14f, 0.2f) / visual.localScale.x);
            Fade(core, Pink, Violet, 0.8f);

            ParticleSystem motes = Particles(root.transform, "Motes", Spark);
            Trail(motes, 14f);
            Sphere(motes, 0.12f);
            Shape(motes, new Vector2(0.4f, 0.7f), new Vector2(0.05f, 0.25f), new Vector2(0.03f, 0.06f), gravity: -0.05f);
            Fade(motes, Pink, Violet);
            ScaleOverLife(motes);

            var lightHolder = new GameObject("Light");
            lightHolder.transform.SetParent(root.transform, false);
            var light = lightHolder.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = Violet;
            light.range = 2.5f;
            light.intensity = 2f;
            light.shadows = LightShadows.None;

            ParticleSystem burst = Particles(root.transform, "Burst", Spark);
            PelletGunFxBuilder.Burst(burst, 24);
            PelletGunFxBuilder.Cone(burst, 70f, 0.05f);
            Shape(burst, new Vector2(0.3f, 0.6f), new Vector2(1f, 3f), new Vector2(0.02f, 0.05f), gravity: 0.4f);
            Fade(burst, Pink, Violet);
            Stretch(burst, 1.4f, 0.03f);

            var gravityShot = root.AddComponent<GravityShot>();
            SerializedFields.Edit(gravityShot, so =>
            {
                SerializedFields.SetFloat(so, "speed", ShotSpeed);
                SerializedFields.SetFloat(so, "hitRadius", ShotRadius);
                SerializedFields.SetFloat(so, "lifetime", ShotLifetime);
                SerializedFields.SetObjects(so, "lingering", new[] { motes });
                SerializedFields.Set(so, "visual", visual);
                SerializedFields.Set(so, "burst", burst);
            });
        }

        // ── The film ─────────────────────────────────────────────────────────

        /// <summary>
        /// The stasis shimmer, recoloured violet with its veins turned well down: a soap film, not
        /// a cage. Fully shown at rest; GravityBubbleShell drives the wrap and the last-quarter
        /// flicker per renderer.
        /// </summary>
        private static Material EnsureFilmMaterial(Material stasis)
        {
            Material film = EnsureMaterial(FilmPath, () => new Material(stasis));
            film.shader = stasis.shader;
            film.SetColor("_Color", FilmColour);
            film.SetFloat("_BodyAlpha", 0.08f);
            film.SetFloat("_RimStrength", 1.4f);
            film.SetFloat("_RimPower", 2.5f);
            film.SetFloat("_VeinStrength", 0.35f);
            film.SetFloat("_VeinScale", 0.9f);
            film.SetFloat("_VeinSpeed", 0.3f);
            film.SetFloat("_Appear", 1f);
            film.SetFloat("_Remaining", 1f);
            EditorUtility.SetDirty(film);
            return film;
        }

        /// <summary>The film, its pivot at its centre: GravityBubbleShell puts that on the body's centre.</summary>
        private static void BuildFilm(GameObject root, GameObject bubbleModel, Material film)
        {
            GameObject sphere = PlaceModel(bubbleModel, root.transform, "Model");
            Swap(sphere, GlassSlot, film);
            Seat(sphere, Vector3.one * 0.5f);
        }

        /// <summary>Violet droplets flung outward from a quick flash: the bubble burst. Authored at one metre.</summary>
        private static void BuildPop(GameObject root)
        {
            ParticleSystem droplets = Particles(root.transform, "Droplets", Spark);
            StandAlone(droplets);
            PelletGunFxBuilder.Burst(droplets, 40);
            Sphere(droplets, 0.45f, 0f);
            Shape(droplets, new Vector2(0.5f, 0.9f), new Vector2(0.8f, 1.8f), new Vector2(0.015f, 0.035f), gravity: 0.5f);
            Fade(droplets, Pink, Violet);
            Stretch(droplets, 1.6f, 0.04f);

            ParticleSystem flash = Particles(droplets.transform, "Flash", Spark);
            Riding(flash);
            PelletGunFxBuilder.Burst(flash, 1);
            Shape(flash, new Vector2(0.18f, 0.18f), Vector2.zero, new Vector2(1.1f, 1.1f));
            Fade(flash, Pink, Violet, 0.7f);
            ScaleOverLife(flash, 1.6f);

            ParticleSystem mist = Particles(droplets.transform, "Mist", Smoke);
            Riding(mist);
            PelletGunFxBuilder.Burst(mist, 6);
            Sphere(mist, 0.35f);
            Shape(mist, new Vector2(0.5f, 0.8f), new Vector2(0.1f, 0.3f), new Vector2(0.25f, 0.4f));
            Fade(mist, Violet, Violet, 0.35f);
        }
    }
}
