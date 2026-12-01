using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Stage generation tool.
/// Running it from the menu "Tools > Shinobi > Build Stage 01" copies
/// GameScene into a new Stage01 scene and builds the night stealth level.
/// - South alley (start) -> courtyard -> cover-filled alley -> goal past the gate
/// - Breakable street lamps (BreakableLight) as light sources and shadow spots
/// - Three patrolling guards (EnemyAI) with vision, flashlight and NavMesh
/// - Finally bakes the NavMesh, saves the scene and adds it to Build Settings
/// </summary>
public static class StageBuilder
{
    const string SourceScene = "Assets/Scenes/GameScene.unity";
    const string StageScene = "Assets/Scenes/Stage01.unity";
    const string LampPrefabPath = "Assets/Prefab/StreetLamp.prefab";

    const int EnvLayer = 6;      // Environment
    const int EnemyLayer = 8;    // Enemy
    const int BreakableLayer = 9; // Breakable (breakable lights etc.)

    // Placeholder objects in the source scene (roots with these names are deleted and rebuilt)
    static readonly string[] PlaceholderNames =
    {
        "Ground", "Cube", "Cube (1)", "Cube (2)", "Goal", "Enemy Dummy",
    };
    static readonly string PlaceholderPrefixes = "StreetLamp";

    [MenuItem("Tools/Shinobi/Build Stage 01")]
    public static void BuildStage01()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        if (!File.Exists(SourceScene))
        {
            EditorUtility.DisplayDialog("Stage Builder", $"Source scene not found:\n{SourceScene}", "OK");
            return;
        }

        // --- 1. Copy GameScene to Stage01 and open it (the source scene is left untouched) ---
        var scene = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Single);
        if (File.Exists(StageScene)) AssetDatabase.DeleteAsset(StageScene);
        if (!EditorSceneManager.SaveScene(scene, StageScene))
        {
            Debug.LogError("[StageBuilder] Failed to save Stage01.");
            return;
        }

        var materials = StageMaterials.Create();

        // --- 2. Remove the placeholder geometry ---
        foreach (var root in scene.GetRootGameObjects())
        {
            bool isPlaceholder = System.Array.IndexOf(PlaceholderNames, root.name) >= 0
                                 || root.name.StartsWith(PlaceholderPrefixes);
            if (isPlaceholder) Object.DestroyImmediate(root);
        }

        // --- 3. Stage body ---
        var stage = new GameObject("Stage");
        var geometry = new GameObject("Geometry").transform;
        geometry.SetParent(stage.transform, false);

        var player = Object.FindFirstObjectByType<ShinobiPlayerController>();
        if (player == null)
            Debug.LogWarning("[StageBuilder] ShinobiPlayerController not found. Guard vision targets stay unset.");
        else
        {
            ConfigureShadowStep(player);
            ConfigureKunaiThrower(player);
            BuildPlayerVisual(player, materials);
        }

        BuildGround(geometry, materials);
        BuildStreet(geometry, stage.transform, materials);
        BuildCourtyard(geometry, stage.transform, materials);
        BuildAlley(geometry, stage.transform, materials);
        BuildGoalCompound(geometry, stage.transform, materials);

        BuildGuards(stage.transform, player, materials);
        BuildGoal(stage.transform, materials);

        // --- 4. Night mood and camera framing ---
        ApplyAtmosphere();
        ConfigureAimCamera();

        // --- 5. Bake the NavMesh ---
        var surface = stage.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.layerMask = 1 << EnvLayer;
        surface.BuildNavMesh();

        // Snap guards onto the NavMesh after baking
        foreach (var guard in Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
            SnapToNavMesh(guard.gameObject);

        // --- 6. Save and add to Build Settings ---
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, StageScene);
        AssetDatabase.SaveAssets();
        AddToBuildSettings(StageScene);

        Selection.activeGameObject = stage;
        SceneView.lastActiveSceneView?.FrameSelected();

        int lamps = Object.FindObjectsByType<BreakableLight>(FindObjectsSortMode.None).Length;
        int guards = Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None).Length;
        Debug.Log($"[StageBuilder] Stage01 built (lamps {lamps} / guards {guards} / NavMesh baked)." +
                  " Press Play to try it.");
    }

    // ------------------------------------------------------------------
    // Terrain
    // ------------------------------------------------------------------
    static void BuildGround(Transform parent, StageMaterials.Mats m)
    {
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.SetParent(parent, false);
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(8f, 1f, 8f);   // 80m x 80m
        ground.layer = EnvLayer;
        ground.GetComponent<Renderer>().sharedMaterial = m.Ground;

        // Central road (visual only, one slab high)
        Box(parent, "Main Road", new Vector3(0f, 0.02f, -3f), new Vector3(11f, 0.04f, 58f), m.Road);
        Box(parent, "Compound Ground", new Vector3(0f, 0.025f, 25.5f), new Vector3(33f, 0.03f, 10f), m.Road);
    }

    static void BuildStreet(Transform geo, Transform stage, StageMaterials.Mats m)
    {
        // Narrow starting alley (z: -32 .. -14)
        Box(geo, "Street West Wall", new Vector3(-7.5f, 2.5f, -24f), new Vector3(1f, 5f, 20f), m.Wall);
        Box(geo, "Street East Wall", new Vector3(7.5f, 2.5f, -24f), new Vector3(1f, 5f, 20f), m.Wall);
        Box(geo, "Street South Wall", new Vector3(0f, 2.5f, -34f), new Vector3(16f, 5f, 1f), m.Wall);

        // Cover that casts shadows
        Crate(geo, new Vector3(-4.6f, -25f), m);
        Crate(geo, new Vector3(-4.6f, -25f), m, true);
        Crate(geo, new Vector3(4.5f, -22f), m);
        Crate(geo, new Vector3(3.6f, -28f), m);

        Lamp(stage, m, -5.7f, -27f, 6.5f, 9f);
        Lamp(stage, m, 5.7f, -20f, 6.5f, 9f);
    }

    static void BuildCourtyard(Transform geo, Transform stage, StageMaterials.Mats m)
    {
        // Buildings enclosing the courtyard (x: -12 .. 12, z: -14 .. 6)
        Box(geo, "West Building", new Vector3(-15f, 3f, -4f), new Vector3(6f, 6f, 20f), m.Wall);
        Box(geo, "East Building", new Vector3(15f, 3f, -4f), new Vector3(6f, 6f, 20f), m.Wall);
        Box(geo, "North West Block", new Vector3(-14f, 2.5f, 8f), new Vector3(8f, 5f, 4f), m.Wall);
        Box(geo, "North East Block", new Vector3(14f, 2.5f, 8f), new Vector3(8f, 5f, 4f), m.Wall);

        // Low cover and crates in the courtyard
        Box(geo, "Low Wall", new Vector3(0f, 0.9f, -2f), new Vector3(7f, 1.8f, 0.6f), m.Wall);
        Crate(geo, new Vector3(-6f, -6f), m);
        Crate(geo, new Vector3(-6f, -6f), m, true);
        Crate(geo, new Vector3(5.5f, 1f), m);
        Crate(geo, new Vector3(-2.5f, -10f), m);
        Crate(geo, new Vector3(9f, -11f), m);

        Lamp(stage, m, -10f, -4f, 8f, 12f);
        Lamp(stage, m, 10f, 3f, 8f, 12f);
    }

    static void BuildAlley(Transform geo, Transform stage, StageMaterials.Mats m)
    {
        // Cover-heavy alley (x: -10 .. 10, z: 10 .. 20)
        Box(geo, "Alley West Building", new Vector3(-14f, 3f, 15f), new Vector3(8f, 6f, 10f), m.Wall);
        Box(geo, "Alley East Building", new Vector3(14f, 3f, 15f), new Vector3(8f, 6f, 10f), m.Wall);

        Crate(geo, new Vector3(-7f, 11f), m);
        Crate(geo, new Vector3(-7f, 11f), m, true);
        Crate(geo, new Vector3(6.5f, 19f), m);
        Crate(geo, new Vector3(8f, 11.5f), m);

        Lamp(stage, m, -7f, 12f, 6.5f, 10f);
        Lamp(stage, m, 7f, 17f, 6.5f, 10f);
    }

    static void BuildGoalCompound(Transform geo, Transform stage, StageMaterials.Mats m)
    {
        // Gate (z = 20, passage at x -5 .. 5)
        Box(geo, "Gate Wall West", new Vector3(-11.5f, 2.5f, 20f), new Vector3(13f, 5f, 1f), m.Wall);
        Box(geo, "Gate Wall East", new Vector3(11.5f, 2.5f, 20f), new Vector3(13f, 5f, 1f), m.Wall);

        // Goal compound
        Box(geo, "Compound West Wall", new Vector3(-17f, 2.5f, 25.5f), new Vector3(2f, 5f, 11f), m.Wall);
        Box(geo, "Compound East Wall", new Vector3(17f, 2.5f, 25.5f), new Vector3(2f, 5f, 11f), m.Wall);
        Box(geo, "Compound Back Wall", new Vector3(0f, 2.5f, 31f), new Vector3(35f, 5f, 1f), m.Wall);

        // Torii gate and stone steps
        Box(geo, "Torii Pillar L", new Vector3(-2.2f, 2.2f, 28.5f), new Vector3(0.45f, 4.4f, 0.45f), m.Wall);
        Box(geo, "Torii Pillar R", new Vector3(2.2f, 2.2f, 28.5f), new Vector3(0.45f, 4.4f, 0.45f), m.Wall);
        Box(geo, "Torii Lintel", new Vector3(0f, 4.5f, 28.5f), new Vector3(5.6f, 0.5f, 0.5f), m.Wall);
        Box(geo, "Shrine Step", new Vector3(0f, 0.15f, 27f), new Vector3(6f, 0.3f, 3f), m.Wall);

        Crate(geo, new Vector3(-6f, 25f), m);
        Crate(geo, new Vector3(6f, 29f), m);
        Crate(geo, new Vector3(-12f, 28f), m);

        Lamp(stage, m, 0f, 23f, 7f, 10f);
        Lamp(stage, m, -12f, 27f, 7f, 11f);
        Lamp(stage, m, 12f, 27f, 7f, 11f);
    }

    // ------------------------------------------------------------------
    // Guards
    // ------------------------------------------------------------------
    static void BuildGuards(Transform stage, ShinobiPlayerController player, StageMaterials.Mats m)
    {
        var guards = new GameObject("Guards").transform;
        guards.SetParent(stage, false);
        var waypointRoot = new GameObject("Waypoints").transform;
        waypointRoot.SetParent(stage, false);

        // One lookup of the shared cast look for the whole guard squad
        var look = CastLook.Load();

        BuildGuard(guards, waypointRoot, player, m, look, "Guard A (Courtyard)", new Vector3(0f, 1f, -6f), new Vector2[]
        {
            new Vector2(0f, -11f), new Vector2(8f, -4f), new Vector2(0f, 3f), new Vector2(-8f, -4f),
        }, 9f);   // First guard: shorter vision, easier to avoid outdoors

        BuildGuard(guards, waypointRoot, player, m, look, "Guard B (Alley)", new Vector3(0f, 1f, 12f), new Vector2[]
        {
            new Vector2(-6f, 12f), new Vector2(6f, 13f), new Vector2(6f, 18f), new Vector2(-6f, 17f),
        }, 11f);  // Mid level: standard

        BuildGuard(guards, waypointRoot, player, m, look, "Guard C (Compound)", new Vector3(0f, 1f, 23f), new Vector2[]
        {
            new Vector2(0f, 23f), new Vector2(10f, 27f), new Vector2(-10f, 27f),
        }, 13f);  // Last guard: longest vision
    }

    static void BuildGuard(Transform parent, Transform waypointRoot, ShinobiPlayerController player,
                           StageMaterials.Mats m, CastLook look, string name, Vector3 spawn,
                           Vector2[] patrol, float viewDistance)
    {
        var guard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        guard.name = name;
        guard.transform.SetParent(parent, false);
        guard.transform.position = spawn;
        guard.layer = EnemyLayer;
        guard.GetComponent<Renderer>().sharedMaterial = m.Guard;
        Object.DestroyImmediate(guard.GetComponent<CapsuleCollider>());
        var body = guard.AddComponent<CapsuleCollider>();
        body.height = 2f;
        body.radius = 0.5f;
        body.center = Vector3.zero;

        // Eyes and flashlight
        var eyes = new GameObject("Eyes").transform;
        eyes.SetParent(guard.transform, false);
        eyes.localPosition = new Vector3(0f, 0.55f, 0.15f);

        var flashlight = new GameObject("Flashlight");
        flashlight.transform.SetParent(eyes, false);
        var light = flashlight.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color(1f, 0.93f, 0.78f);
        light.intensity = 5f;
        light.range = viewDistance + 1f;   // Reach slightly beyond the vision distance
        light.spotAngle = 70f;
        light.innerSpotAngle = 42f;
        light.shadows = LightShadows.Soft;
        flashlight.AddComponent<UniversalAdditionalLightData>();

        // EnemyAI requires NavMeshAgent, so adding it also adds the agent
        var ai = guard.AddComponent<EnemyAI>();

        var agent = guard.GetComponent<UnityEngine.AI.NavMeshAgent>();
        agent.speed = 2f;
        agent.acceleration = 8f;
        agent.angularSpeed = 240f;
        agent.radius = 0.5f;
        agent.height = 2f;
        agent.baseOffset = 1f;
        agent.stoppingDistance = 0.4f;

        // Same voxel ninja as the player. The capsule stays as the hidden parent that carries
        // the collider, the agent and every EnemyAI decision.
        ApplyGuardBody(guard, name, look);

        var wpRoot = new GameObject(name + " Waypoints").transform;
        wpRoot.SetParent(waypointRoot, false);
        var points = new List<Transform>(patrol.Length);
        for (int i = 0; i < patrol.Length; i++)
        {
            var wp = new GameObject($"WP{i}").transform;
            wp.SetParent(wpRoot, false);
            wp.position = new Vector3(patrol[i].x, 0f, patrol[i].y);
            points.Add(wp);
        }

        var so = new SerializedObject(ai);
        var playerProp = so.FindProperty("player");
        if (player != null) playerProp.objectReferenceValue = player.transform;
        so.FindProperty("eyes").objectReferenceValue = eyes;
        var wps = so.FindProperty("waypoints");
        wps.arraySize = points.Count;
        for (int i = 0; i < points.Count; i++)
            wps.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
        so.FindProperty("occluderMask").intValue = 1 << EnvLayer;
        // State colour: painted on the ninja body, or on the capsule when no model was found
        so.FindProperty("statusRenderer").objectReferenceValue = guard.GetComponent<Renderer>();
        so.FindProperty("visuals").objectReferenceValue = guard.GetComponentInChildren<GuardAnimator>();
        so.FindProperty("viewDistance").floatValue = viewDistance;
        so.FindProperty("viewAngle").floatValue = 70f;
        so.FindProperty("shadowDetectRange").floatValue = 2f;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // Everything the cast shares: one model, one controller and one set of measured clip
    // speeds, resolved once per stage build instead of once per guard.
    class CastLook
    {
        public GameObject Model;
        public LocomotionClips Clips;
        public RuntimeAnimatorController Controller;
        public float WalkSpeed = -1f;   // Measured on the first guard body that uses this look
        public float RunSpeed = -1f;

        private readonly Dictionary<Material, Material> guardMaterials = new Dictionary<Material, Material>();

        /// <summary>Crimson variant of a part material, shared by the whole squad.</summary>
        public Material GuardMaterial(Material source)
        {
            if (guardMaterials.TryGetValue(source, out var variant)) return variant;

            variant = LoadOrCreateGuardMaterial(source);
            guardMaterials[source] = variant;
            return variant;
        }

        public static CastLook Load()
        {
            var look = new CastLook
            {
                Model = FindPlayerModel(),
                Clips = CollectLocomotionClips(),
            };

            if (look.Model != null)
            {
                look.Controller =
                    AssetDatabase.LoadAssetAtPath<AnimatorController>(LocomotionControllerPath) ??
                    BuildLocomotionController(look.Clips);
            }

            return look;
        }
    }

    // Give a guard the same ninja body as the player, with the shared locomotion controller.
    // Only the visuals change: the capsule keeps the collider and the agent, and GuardAnimator
    // just reads the agent's velocity, so patrol, vision and chase stay exactly as they were.
    static void ApplyGuardBody(GameObject guard, string label, CastLook look)
    {
        if (look.Model == null) return;   // No model asset: the capsule stays visible

        var body = CreateBodyModel(guard.transform, look.Model, label + " Body");
        ApplyGuardLook(body, look);
        var animator = EnsureHumanoidAnimator(body, look.Model, "guard");
        animator.runtimeAnimatorController = look.Controller;

        // The clips are identical for every guard, so they are measured once
        if (look.WalkSpeed < 0f)
        {
            look.WalkSpeed = MeasureClipGroundSpeed(animator, look.Clips.Walk);
            look.RunSpeed = MeasureClipGroundSpeed(animator, look.Clips.Run);
        }

        var driver = body.AddComponent<GuardAnimator>();
        driver.SetGroundSpeeds(look.WalkSpeed, look.RunSpeed);
    }

    // All Stage01 terrain is on the Environment layer, so set the Shadow Step masks explicitly.
    // (so Stage01 does not inherit stale mask values saved in GameScene)
    static void ConfigureShadowStep(ShinobiPlayerController player)
    {
        var shadowStep = player.GetComponent<ShadowStepAbility>();
        if (shadowStep == null) return;

        var so = new SerializedObject(shadowStep);
        var ground = so.FindProperty("groundMask");
        var occluder = so.FindProperty("occluderMask");
        if (ground != null) ground.intValue = 1 << EnvLayer;
        if (occluder != null) occluder.intValue = 1 << EnvLayer;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // Kunai aiming/hit layers are Environment + Breakable.
    // (independent of GameScene so it can hit lamp bulbs)
    static void ConfigureKunaiThrower(ShinobiPlayerController player)
    {
        var thrower = player.GetComponent<KunaiThrower>();
        if (thrower == null) return;

        var so = new SerializedObject(thrower);
        var aim = so.FindProperty("aimMask");
        if (aim != null) aim.intValue = (1 << EnvLayer) | (1 << BreakableLayer);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------
    // Player visual (voxel ninja driven by humanoid clips, or a primitive ninja)
    // ------------------------------------------------------------------

    // Player visual: the Asset Store model "3D Voxel Model - Ninja Character".
    // Its own file ships a T-pose only (no locomotion clips), so the Mixamo clips in
    // PlayerModelFolder still drive it: the voxel rig is Humanoid, and humanoid clips
    // retarget onto any humanoid skeleton.
    const string VoxelNinjaPrefab = "Assets/Ninja Character/Prefabs/Ninja.prefab";
    const string VoxelNinjaModel = "Assets/Ninja Character/Models/Ninja_Tpose.dae";
    const float PlayerModelYaw = 0f;   // The model's own forward; 180 if it runs backwards

    // Put FBX files downloaded from Mixamo here (subfolders are fine).
    //   Character : the skinned FBX downloaded with "With Skin"
    //   Motion    : an FBX downloaded with "Without Skin". When the file name
    //               contains Idle / Walk / Run / Jump it is assigned automatically
    // PlayerVisual.prefab takes priority when present.
    const string PlayerModelFolder = "Assets/Character/Player";
    const string PlayerVisualPrefab = PlayerModelFolder + "/PlayerVisual.prefab";
    const float PlayerHeight = 1.78f;   // Same height as the primitive ninja

    // Parameter names shared with ShinobiLocomotion (per-clip playback rate)
    const string WalkPlaybackParameter = "WalkPlayback";
    const string RunPlaybackParameter = "RunPlayback";

    // Playback rate of the run clip at full speed (matches ShinobiLocomotion's default)
    const float RunPlaybackAtFullSpeed = 1.0f;

    // The controller shared by the player and by every guard (built once per stage build)
    const string LocomotionControllerPath = PlayerModelFolder + "/PlayerAnimator.controller";

    // Guards wear a warm crimson variant of every part material, so the squad reads apart from
    // the player at a glance. GuardAnimator's state colour paints on top of these, and its
    // patrol state leaves them exactly as they are. Values are a multiplier on the texture.
    const string GuardMaterialFolder = "Assets/GuardMaterials";
    static readonly Color GuardTint = new Color(0.95f, 0.45f, 0.35f);
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    struct LocomotionClips
    {
        public AnimationClip Idle, Walk, Run, Air;
    }

    static void BuildPlayerVisual(ShinobiPlayerController player, StageMaterials.Mats m)
    {
        ConfigureMixamoImports();   // Normalize Humanoid/loop settings (no-op when already correct)

        var model = FindPlayerModel();
        if (model == null)
        {
            BuildShinobiBody(player, m);
            Debug.Log($"[StageBuilder] No player model found, so a primitive ninja was built." +
                      $" Drop Mixamo FBX files into {PlayerModelFolder} and rebuild to replace it.");
            return;
        }

        BuildPlayerBody(player, model);
        Debug.Log($"[StageBuilder] Using player model: {AssetDatabase.GetAssetPath(model)}");
    }

    // Prefer the voxel ninja, then PlayerVisual.prefab. Otherwise pick the FBX in the
    // folder that has a mesh (motion-only FBX files without a skin contain no mesh).
    static GameObject FindPlayerModel()
    {
        var ninja = AssetDatabase.LoadAssetAtPath<GameObject>(VoxelNinjaPrefab);
        if (ninja != null) return ninja;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerVisualPrefab);
        if (prefab != null) return prefab;
        if (!AssetDatabase.IsValidFolder(PlayerModelFolder)) return null;

        GameObject best = null;
        long bestSize = -1;
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { PlayerModelFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;
            if (!HasMesh(path)) continue;

            long size = new FileInfo(path).Length;
            if (size <= bestSize) continue;
            best = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            bestSize = size;
        }
        return best;
    }

    static bool HasMesh(string modelPath)
    {
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
            if (asset is Mesh || asset is SkinnedMeshRenderer) return true;
        return false;
    }

    // Instantiate the ninja body under a character root and fit it to the capsule there.
    // The placeholder primitive is hidden; the capsule keeps handling collision.
    static GameObject CreateBodyModel(Transform root, GameObject modelAsset, string bodyName)
    {
        // Hide the original capsule visuals (CharacterController / CapsuleCollider stay)
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            r.enabled = false;

        var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root);
        model.name = bodyName;
        model.transform.localPosition = new Vector3(0f, FeetOffset(root), 0f);   // Model origins sit at the feet
        model.transform.localRotation = Quaternion.Euler(0f, PlayerModelYaw, 0f);
        model.transform.localScale = Vector3.one;
        SetLayerRecursively(model, root.gameObject.layer);

        // Body colliders would block movement and sight; the capsule handles collision
        foreach (var collider in model.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(collider);

        FitModel(model.transform, root.position.y + FeetOffset(root), PlayerHeight);
        return model;
    }

    // The clips are humanoid, so the model needs a Humanoid Avatar to be driven by them.
    // A skinned FBX carries its own; the voxel ninja prefab is a variant of its model and
    // has none (its file has no clips), so its Avatar is read from the model file.
    // Swap every part material of the body for its crimson guard variant.
    static void ApplyGuardLook(GameObject body, CastLook look)
    {
        foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;

                var variant = look.GuardMaterial(materials[i]);
                if (variant != null) materials[i] = variant;
            }
            renderer.sharedMaterials = materials;
        }
    }

    // A crimson copy of one part material, saved as an asset so the tint survives a scene reload.
    // Existing variants are reused, so the folder is created once and then left alone.
    static Material LoadOrCreateGuardMaterial(Material source)
    {
        if (!AssetDatabase.IsValidFolder(GuardMaterialFolder) &&
            string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets", "GuardMaterials")))
            return null;   // Could not create the folder: keep the original material

        string path = $"{GuardMaterialFolder}/{SafeFileName(source.name)}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            // Keep a saved variant in step with GuardTint, so changing the colour is enough
            if (existing.HasProperty(BaseColorId) && existing.GetColor(BaseColorId) != GuardTint)
            {
                existing.SetColor(BaseColorId, GuardTint);
                EditorUtility.SetDirty(existing);
            }
            return existing;
        }

        var material = new Material(source) { name = source.name + " (Guard)" };
        if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, GuardTint);
        else if (material.HasProperty(ColorId)) material.SetColor(ColorId, GuardTint);

        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static string SafeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrEmpty(name) ? "Guard" : name;
    }

    static Animator EnsureHumanoidAnimator(GameObject model, GameObject modelAsset, string owner)
    {
        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.GetComponentInChildren<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();

        if (animator.avatar == null)
        {
            string modelPath = AssetDatabase.GetAssetPath(modelAsset);
            if (modelPath == VoxelNinjaPrefab) modelPath = VoxelNinjaModel;

            animator.avatar = LoadHumanoidAvatar(modelPath);
            if (animator.avatar == null)
                Debug.LogWarning($"[StageBuilder] The {owner} model has no Humanoid Avatar, " +
                                  "so the humanoid clips cannot drive it.");
        }

        animator.applyRootMotion = false;   // The controller / NavMeshAgent drives the movement
        return animator;
    }

    static void BuildPlayerBody(ShinobiPlayerController player, GameObject modelAsset)
    {
        var model = CreateBodyModel(player.transform, modelAsset, "Shinobi Body");
        WarnIfUntextured(model);

        var clips = CollectLocomotionClips();
        var animator = EnsureHumanoidAnimator(model, modelAsset, "player");

        if (animator.runtimeAnimatorController == null &&
            (clips.Idle != null || clips.Walk != null || clips.Run != null))
        {
            animator.runtimeAnimatorController = BuildLocomotionController(clips);
        }

        // Even when the Animator sits on a child object, put the driver on that same object
        // (a separate object would add an empty Animator and break the animation)
        var driver = animator.GetComponent<ShinobiLocomotion>();
        if (driver == null) driver = animator.gameObject.AddComponent<ShinobiLocomotion>();

        // Measure each clip's ground speed from the animation instead of guessing
        float walkSpeed = MeasureClipGroundSpeed(animator, clips.Walk);
        float runSpeed = MeasureClipGroundSpeed(animator, clips.Run);
        driver.SetGroundSpeeds(walkSpeed, runSpeed);

        // A run cannot be slower than a walk, so such a measurement is unusable
        bool runSpeedIsCredible = runSpeed > 0.5f && (walkSpeed < 0.1f || runSpeed > walkSpeed * 1.15f);
        float runForAlignment = runSpeedIsCredible ? runSpeed : Mathf.Max(walkSpeed * 2.6f, 3f);
        if (!runSpeedIsCredible)
            Debug.LogWarning($"[StageBuilder] Run clip measured {runSpeed:F2} m/s (walk {walkSpeed:F2}), " +
                             $"which cannot be right. A run of {runForAlignment:F2} m/s is assumed instead.");

        // Running faster than the run clip allows makes the legs spin and look like sliding.
        // The base move speed is aligned to "run clip at 1x x 1.1", both raised and lowered,
        // so a value an earlier bad measurement lowered is restored too.
        float aligned = Mathf.Clamp(runForAlignment * RunPlaybackAtFullSpeed, 1.5f, 8f);
        if (Mathf.Abs(player.MoveSpeed - aligned) > 0.05f)
        {
            Debug.Log($"[StageBuilder] Foot-slide fix: move speed {player.MoveSpeed:F2} -> {aligned:F2} m/s " +
                      $"(run clip at 1x is {runForAlignment:F2} m/s x {RunPlaybackAtFullSpeed:F2})");
            player.SetMoveSpeed(aligned);
        }

        Debug.Log($"[StageBuilder] Locomotion  idle={Describe(clips.Idle)} " +
                  $"walk={Describe(clips.Walk, walkSpeed)} run={Describe(clips.Run, runSpeed)} " +
                  $"air={Describe(clips.Air)}");
    }

    static string Describe(AnimationClip clip, float speed = -1f)
    {
        if (clip == null) return "none";
        if (speed < 0f) return $"{clip.name}(humanoid={clip.humanMotion})";
        return $"{clip.name}(humanoid={clip.humanMotion}, 1x {speed:F2} m/s)";
    }

    // Measure the ground speed of a clip at 1x playback, in metres per second of the fitted body.
    // The stride is measured from the pose, relative to the hips. A Mixamo clip's root motion
    // belongs to the clip's own skeleton; retargeting keeps the joint angles but not the stride
    // length, and this model's proportions differ, so averageSpeed overstates the distance the
    // feet really cover. Summing the planted foot's travel over one cycle gives the true stride.
    static float MeasureClipGroundSpeed(Animator animator, AnimationClip clip)
    {
        if (animator == null || clip == null || clip.length < 0.05f) return 0f;
        if (clip.humanMotion == false) return 0f;   // Clip cannot be read as Humanoid

        // Root motion is authored in the model's own space, so the fit-to-capsule scale applies
        float modelScale = Mathf.Abs(animator.transform.lossyScale.x);
        if (modelScale < 0.01f) modelScale = 1f;

        float rootSpeed = new Vector2(clip.averageSpeed.x, clip.averageSpeed.z).magnitude;
        float rootFallback = rootSpeed > 0.2f && rootSpeed < 12f ? rootSpeed * modelScale : 0f;

        var root = animator.transform;
        var left = ShinobiLocomotion.FindFoot(root, animator, "left");
        var right = ShinobiLocomotion.FindFoot(root, animator, "right");
        var hips = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
        if (left == null || right == null || hips == null || AnimationMode.InAnimationMode())
            return rootFallback;

        Vector3 forward = root.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        int samples = Mathf.Clamp(Mathf.RoundToInt(clip.length * 60f), 12, 180);
        float dt = clip.length / samples;
        var leftTrack = new List<Vector3>(samples + 1);
        var rightTrack = new List<Vector3>(samples + 1);

        AnimationMode.StartAnimationMode();
        try
        {
            for (int i = 0; i <= samples; i++)
            {
                AnimationMode.SampleAnimationClip(animator.gameObject, clip, Mathf.Min(i * dt, clip.length));
                // Relative to the hips, so the clip's own root motion is not counted as a step
                leftTrack.Add(left.position - hips.position);
                rightTrack.Add(right.position - hips.position);
            }
        }
        finally
        {
            AnimationMode.StopAnimationMode();
        }

        // The lowest foot height in the cycle is the ground; a foot is planted while it
        // stays near it. During a run's flight phase both feet leave the band.
        float lowest = float.MaxValue;
        float highest = float.MinValue;
        for (int i = 0; i < leftTrack.Count; i++)
        {
            lowest = Mathf.Min(lowest, Mathf.Min(leftTrack[i].y, rightTrack[i].y));
            highest = Mathf.Max(highest, Mathf.Max(leftTrack[i].y, rightTrack[i].y));
        }
        float contactHeight = lowest + Mathf.Clamp((highest - lowest) * 0.15f, 0.02f, 0.06f);

        // While a foot is planted the body travels the distance the foot slides backwards over
        // the hips. Net displacement per contiguous stance ignores the hip sway inside a step,
        // so totalMetres / totalStanceSeconds is the clip's ground speed at 1x.
        float metres = 0f;
        float stanceSeconds = 0f;
        for (int foot = 0; foot < 2; foot++)
        {
            var track = foot == 0 ? leftTrack : rightTrack;
            int start = -1;
            for (int i = 0; i <= samples; i++)
            {
                bool onGround = i < samples
                    ? track[i].y <= contactHeight && track[i + 1].y <= contactHeight
                    : false;

                if (onGround && start < 0) start = i;
                if (!onGround && start >= 0)
                {
                    int frames = i - start;
                    if (frames >= 3)
                    {
                        float travel = -Vector3.Dot(track[i] - track[start], forward);
                        if (travel > 0.01f)
                        {
                            metres += travel;
                            stanceSeconds += frames * dt;
                        }
                    }
                    start = -1;
                }
            }
        }

        // A usable measurement needs a real stance phase with some travel in it
        if (stanceSeconds < 0.05f || metres < 0.05f) return rootFallback;

        float measured = metres / stanceSeconds;
        return measured > 0.2f && measured < 12f ? measured : rootFallback;
    }

    static Avatar LoadHumanoidAvatar(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            var avatar = asset as Avatar;
            if (avatar != null && avatar.isHuman) return avatar;
        }
        return null;
    }

    // Mixamo FBX files default to Generic, so the avatar cannot be shared.
    // Normalize Humanoid and loop settings here (no reimport when already correct).
    static void ConfigureMixamoImports()
    {
        if (!AssetDatabase.IsValidFolder(PlayerModelFolder)) return;

        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { PlayerModelFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) continue;

            string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            bool loop = file.Contains("idle") || file.Contains("walk") || file.Contains("run") || file.Contains("jog");
            bool dirty = false;

            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                dirty = true;
            }

            // Let the Unity importer extract materials and embedded textures
            // (materials in Materials/, embedded textures in <model>.fbm)
            if (importer.materialLocation != ModelImporterMaterialLocation.External)
            {
                importer.materialLocation = ModelImporterMaterialLocation.External;
                dirty = true;
            }

            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            bool clipsChanged = false;
            if (clips != null)
            {
                foreach (var clip in clips)
                {
                    if (clip.loopTime == loop) continue;
                    clip.loopTime = loop;
                    clipsChanged = true;
                }
            }

            if (clipsChanged && clips.Length > 0) importer.clipAnimations = clips;
            if (dirty || clipsChanged) importer.SaveAndReimport();
        }
    }

    // Pick Idle / Walk / Run / Jump or Fall from the file name (and clip name).
    static LocomotionClips CollectLocomotionClips()
    {
        var result = new LocomotionClips();
        if (!AssetDatabase.IsValidFolder(PlayerModelFolder)) return result;

        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { PlayerModelFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();

            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var clip = asset as AnimationClip;
                if (clip == null || clip.length < 0.05f) continue;

                // The importer also publishes a transient __preview__ copy of every clip. It must
                // never end up in the controller (or in the measurement): its root motion differs
                // from the real clip, which made the run measure 2.89 m/s instead of 3.95 m/s.
                if (clip.name.StartsWith("__preview__")) continue;

                string key = file + " " + clip.name.ToLowerInvariant();
                if (result.Idle == null && key.Contains("idle")) result.Idle = clip;
                else if (result.Walk == null && key.Contains("walk")) result.Walk = clip;
                else if (result.Run == null && (key.Contains("run") || key.Contains("jog"))) result.Run = clip;
                else if (result.Air == null && (key.Contains("jump") || key.Contains("fall"))) result.Air = clip;
            }
        }
        return result;
    }

    // Build a controller that switches Idle -> Walk -> Run on Speed (gait: 0=idle, 0.5=walk, 1=full run).
    // Walk and Run each own a playback-rate parameter; ShinobiLocomotion writes
    // "actual move speed / the clip's ground speed at 1x" into it, so the feet
    // push the ground at the speed the body travels (foot-slide fix).
    // Grounded switches to the air state; Dashing is only written by ShinobiLocomotion.
    static RuntimeAnimatorController BuildLocomotionController(LocomotionClips clips)
    {
        string controllerPath = LocomotionControllerPath;
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
            AssetDatabase.DeleteAsset(controllerPath);

        var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Dashing", AnimatorControllerParameterType.Bool);
        controller.AddParameter(WalkPlaybackParameter, AnimatorControllerParameterType.Float);
        controller.AddParameter(RunPlaybackParameter, AnimatorControllerParameterType.Float);

        var machine = controller.layers[0].stateMachine;

        AnimatorState idle = clips.Idle != null ? AddState(machine, "Idle", clips.Idle) : null;
        AnimatorState walk = clips.Walk != null ? AddState(machine, "Walk", clips.Walk, WalkPlaybackParameter) : null;
        AnimatorState run = clips.Run != null ? AddState(machine, "Run", clips.Run, RunPlaybackParameter) : null;

        var ground = new List<AnimatorState>();
        if (idle != null) ground.Add(idle);
        if (walk != null) ground.Add(walk);
        if (run != null) ground.Add(run);

        if (ground.Count == 0)
        {
            AssetDatabase.SaveAssets();   // Empty controller when there are no clips
            return controller;
        }

        machine.defaultState = idle ?? walk ?? run;

        // Idle <-> moving
        if (idle != null)
        {
            var moving = walk ?? run;
            if (moving != null)
            {
                Connect(idle, moving, 0.15f, AnimatorConditionMode.Greater, 0.05f, "Speed");
                Connect(moving, idle, 0.2f, AnimatorConditionMode.Less, 0.05f, "Speed");
            }
        }

        // Walk <-> run
        if (walk != null && run != null)
        {
            Connect(walk, run, 0.15f, AnimatorConditionMode.Greater, 0.6f, "Speed");
            Connect(run, walk, 0.15f, AnimatorConditionMode.Less, 0.55f, "Speed");
        }

        // Air
        if (clips.Air != null)
        {
            var air = AddState(machine, "Air", clips.Air);
            foreach (var state in ground)
                Connect(state, air, 0.12f, AnimatorConditionMode.IfNot, 0f, "Grounded");

            // Only return after landing (without Grounded it leaves Air instantly)
            if (run != null)
                ConnectWhileGrounded(air, run, 0.12f, AnimatorConditionMode.Greater, 0.6f, "Speed");
            if (idle != null)
                ConnectWhileGrounded(air, idle, 0.15f, AnimatorConditionMode.Less, 0.05f, "Speed");

            var fallback = walk ?? (idle == null ? run : null);
            if (fallback != null) ConnectWhileGrounded(air, fallback, 0.12f);
        }

        AssetDatabase.SaveAssets();
        return controller;
    }

    static AnimatorState AddState(AnimatorStateMachine machine, string name, Motion motion, string playbackParameter = null)
    {
        var state = machine.AddState(name);
        state.motion = motion;
        if (!string.IsNullOrEmpty(playbackParameter))
        {
            state.speedParameterActive = true;
            state.speedParameter = playbackParameter;
        }
        return state;
    }

    static void Connect(AnimatorState from, AnimatorState to, float duration,
                        AnimatorConditionMode mode, float threshold, string parameter)
    {
        var transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = duration;
        transition.AddCondition(mode, threshold, parameter);
    }

    // Air -> ground states (only while Grounded is true)
    static void ConnectWhileGrounded(AnimatorState from, AnimatorState to, float duration,
                                     AnimatorConditionMode mode, float threshold, string parameter)
    {
        var transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = duration;
        transition.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        transition.AddCondition(mode, threshold, parameter);
    }

    // Grounded only (fallback for intermediate speeds)
    static void ConnectWhileGrounded(AnimatorState from, AnimatorState to, float duration)
    {
        var transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.duration = duration;
        transition.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
    }

    // Scale the model to the target height and plant its feet on the player's feet.
    // (prevents floating/sinking even when the pivot is at the hips)
    static void FitModel(Transform model, float worldFeetY, float targetHeight)
    {
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;

        Bounds bounds = GetBounds(renderers);
        float height = bounds.size.y;
        if (height > 0.05f && (height < targetHeight * 0.9f || height > targetHeight * 1.1f))
            model.localScale *= targetHeight / height;

        bounds = GetBounds(renderers);   // Recompute after scaling
        model.localPosition += Vector3.up * (worldFeetY - bounds.min.y);
    }

    static Bounds GetBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    // Materials and textures are extracted by the Unity model importer, so this
    // only checks that a texture is really assigned (and warns otherwise).
    static void WarnIfUntextured(GameObject model)
    {
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;

                bool hasTexture =
                    (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null) ||
                    (material.HasProperty("_MainTex") && material.GetTexture("_MainTex") != null);
                if (hasTexture) continue;

                Debug.LogWarning($"[StageBuilder] Material '{material.name}' on {renderer.name} has no texture." +
                                 $" Select the model in {PlayerModelFolder} and check the Materials tab" +
                                 $" (Extract Materials / Extract Textures).");
            }
        }
    }

    static void SetLayerRecursively(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (var child in go.transform)
            SetLayerRecursively(((Transform)child).gameObject, layer);
    }

    // Hide the placeholder capsule (Unity default mesh) and build a ninja from primitives.
    // With no model asset, the hood, eye slit, scarf, belt and back sword are made in code.
    // Body parts get no colliders (the original capsule handles collision).
    static void BuildShinobiBody(ShinobiPlayerController player, StageMaterials.Mats m)
    {
        var root = player.transform;

        // Hide the original capsule visuals (CharacterController / CapsuleCollider stay)
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            r.enabled = false;

        var body = new GameObject("Shinobi Body").transform;
        body.SetParent(root, false);
        body.localPosition = new Vector3(0f, FeetOffset(root), 0f);   // Origin is the capsule center, so lower it to the feet

        // --- Legs (feet at y=0, height about 1.78 m) ---
        Part(body, "Thigh L", PrimitiveType.Cube, new Vector3(-0.13f, 0.72f, 0f), new Vector3(0.16f, 0.46f, 0.18f), m.NinjaCloth);
        Part(body, "Thigh R", PrimitiveType.Cube, new Vector3(0.13f, 0.72f, 0f), new Vector3(0.16f, 0.46f, 0.18f), m.NinjaCloth);
        Part(body, "Shin L", PrimitiveType.Cube, new Vector3(-0.13f, 0.34f, 0.01f), new Vector3(0.14f, 0.40f, 0.16f), m.NinjaWrap);
        Part(body, "Shin R", PrimitiveType.Cube, new Vector3(0.13f, 0.34f, 0.01f), new Vector3(0.14f, 0.40f, 0.16f), m.NinjaWrap);
        Part(body, "Foot L", PrimitiveType.Cube, new Vector3(-0.13f, 0.06f, 0.07f), new Vector3(0.14f, 0.12f, 0.30f), m.NinjaCloth);
        Part(body, "Foot R", PrimitiveType.Cube, new Vector3(0.13f, 0.06f, 0.07f), new Vector3(0.14f, 0.12f, 0.30f), m.NinjaCloth);

        // --- Hips and torso ---
        Part(body, "Hips", PrimitiveType.Cube, new Vector3(0f, 0.97f, 0f), new Vector3(0.38f, 0.24f, 0.26f), m.NinjaCloth);
        Part(body, "Waist", PrimitiveType.Cube, new Vector3(0f, 1.12f, 0f), new Vector3(0.34f, 0.16f, 0.23f), m.NinjaCloth);
        Part(body, "Belt", PrimitiveType.Cube, new Vector3(0f, 1.02f, 0f), new Vector3(0.41f, 0.09f, 0.29f), m.NinjaWrap);
        Part(body, "Belt knot", PrimitiveType.Cube, new Vector3(0f, 1.01f, 0.15f), new Vector3(0.09f, 0.09f, 0.05f), m.NinjaScarf);
        Part(body, "Chest", PrimitiveType.Cube, new Vector3(0f, 1.32f, 0f), new Vector3(0.44f, 0.32f, 0.27f), m.NinjaCloth);
        Part(body, "Chest strap", PrimitiveType.Cube, new Vector3(0f, 1.33f, 0.14f), new Vector3(0.10f, 0.38f, 0.02f), m.NinjaWrap, new Vector3(0f, 0f, 28f));

        // --- Arms (shoulder -> upper arm -> forearm -> hand) ---
        Part(body, "Shoulder L", PrimitiveType.Sphere, new Vector3(-0.25f, 1.42f, 0f), new Vector3(0.18f, 0.16f, 0.20f), m.NinjaCloth);
        Part(body, "Shoulder R", PrimitiveType.Sphere, new Vector3(0.25f, 1.42f, 0f), new Vector3(0.18f, 0.16f, 0.20f), m.NinjaCloth);
        Part(body, "Upper arm L", PrimitiveType.Cube, new Vector3(-0.29f, 1.22f, 0f), new Vector3(0.11f, 0.34f, 0.13f), m.NinjaCloth, new Vector3(0f, 0f, 8f));
        Part(body, "Upper arm R", PrimitiveType.Cube, new Vector3(0.29f, 1.22f, 0f), new Vector3(0.11f, 0.34f, 0.13f), m.NinjaCloth, new Vector3(0f, 0f, -8f));
        Part(body, "Forearm L", PrimitiveType.Cube, new Vector3(-0.33f, 0.98f, 0.02f), new Vector3(0.10f, 0.30f, 0.12f), m.NinjaWrap);
        Part(body, "Forearm R", PrimitiveType.Cube, new Vector3(0.33f, 0.98f, 0.02f), new Vector3(0.10f, 0.30f, 0.12f), m.NinjaWrap);
        Part(body, "Hand L", PrimitiveType.Cube, new Vector3(-0.35f, 0.80f, 0.03f), new Vector3(0.09f, 0.10f, 0.11f), m.NinjaCloth);
        Part(body, "Hand R", PrimitiveType.Cube, new Vector3(0.35f, 0.80f, 0.03f), new Vector3(0.09f, 0.10f, 0.11f), m.NinjaCloth);

        // --- Head (hood + eye slit) ---
        Part(body, "Neck", PrimitiveType.Cylinder, new Vector3(0f, 1.51f, 0f), new Vector3(0.12f, 0.05f, 0.12f), m.NinjaWrap);
        Part(body, "Hood", PrimitiveType.Sphere, new Vector3(0f, 1.66f, -0.01f), new Vector3(0.21f, 0.24f, 0.22f), m.NinjaCloth);
        Part(body, "Face", PrimitiveType.Cube, new Vector3(0f, 1.65f, 0.10f), new Vector3(0.19f, 0.07f, 0.06f), m.NinjaSkin);

        // --- Scarf (neck + tail flowing backwards) ---
        Part(body, "Scarf", PrimitiveType.Cube, new Vector3(0f, 1.48f, 0f), new Vector3(0.28f, 0.10f, 0.24f), m.NinjaScarf);
        Part(body, "Scarf tail 1", PrimitiveType.Cube, new Vector3(-0.02f, 1.28f, -0.19f), new Vector3(0.13f, 0.42f, 0.05f), m.NinjaScarf, new Vector3(-14f, 0f, 4f));
        Part(body, "Scarf tail 2", PrimitiveType.Cube, new Vector3(-0.04f, 1.02f, -0.27f), new Vector3(0.11f, 0.30f, 0.04f), m.NinjaScarf, new Vector3(-22f, 0f, 6f));

        // --- Back sword (scabbard + grip + guard) ---
        Part(body, "Sheath", PrimitiveType.Cube, new Vector3(0.06f, 1.24f, -0.20f), new Vector3(0.055f, 0.95f, 0.07f), m.NinjaSteel, new Vector3(0f, 0f, 32f));
        Part(body, "Tsuba", PrimitiveType.Cylinder, new Vector3(0.315f, 1.645f, -0.20f), new Vector3(0.14f, 0.012f, 0.14f), m.NinjaSteel, new Vector3(0f, 0f, 32f));
        Part(body, "Hilt", PrimitiveType.Cube, new Vector3(0.35f, 1.72f, -0.20f), new Vector3(0.05f, 0.30f, 0.06f), m.NinjaWrap, new Vector3(0f, 0f, 32f));
    }

    // Distance from the player origin down to the feet. The origin is the capsule center, so usually -1.
    static float FeetOffset(Transform player)
    {
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) return cc.center.y - cc.height * 0.5f;

        var capsule = player.GetComponent<CapsuleCollider>();
        if (capsule != null) return capsule.center.y - capsule.height * 0.5f;

        return -1f;
    }

    // Create one body part. Its primitive collider is removed, so it is purely visual.
    static void Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale,
                     Material material, Vector3? euler = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());

        var t = go.transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localScale = scale;
        if (euler.HasValue) t.localRotation = Quaternion.Euler(euler.Value);

        go.GetComponent<Renderer>().sharedMaterial = material;
    }

    static void SnapToNavMesh(GameObject agentObject)
    {
        var agent = agentObject.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent == null) return;
        if (UnityEngine.AI.NavMesh.SamplePosition(agentObject.transform.position, out UnityEngine.AI.NavMeshHit hit, 3f, UnityEngine.AI.NavMesh.AllAreas))
            agentObject.transform.position = hit.position + Vector3.up * agent.baseOffset;
    }

    // ------------------------------------------------------------------
    // Goal
    // ------------------------------------------------------------------
    static void BuildGoal(Transform stage, StageMaterials.Mats m)
    {
        var goal = Box(stage, "Goal", new Vector3(0f, 1.3f, 28.5f), new Vector3(3.2f, 2.4f, 0.6f), m.Goal);
        var collider = goal.GetComponent<BoxCollider>();
        collider.isTrigger = true;
        goal.AddComponent<GoalZone>();

        // Give the goal a faint glow so it stands out
        var glow = new GameObject("Goal Glow");
        glow.transform.SetParent(goal.transform, false);
        var light = glow.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.5f, 1f, 0.65f);
        light.intensity = 2.5f;
        light.range = 7f;
        glow.AddComponent<UniversalAdditionalLightData>();
        glow.AddComponent<DecorativeLight>();
    }

    // ------------------------------------------------------------------
    // Environment
    // ------------------------------------------------------------------
    static void ApplyAtmosphere()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.03f, 0.04f, 0.07f);
        RenderSettings.fogStartDistance = 18f;
        RenderSettings.fogEndDistance = 78f;

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.08f, 0.09f, 0.14f);
        RenderSettings.skybox = null;

        // The sun inherited from GameScene stays as visual moonlight only.
        // Lights with DecorativeLight never enter LightRegistry, so ShadowUtility's
        // "outdoors is bright" rule ignores them and lamp shadow pockets stay dark.
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            if (light.GetComponent<DecorativeLight>() == null)
                light.gameObject.AddComponent<DecorativeLight>();
        }
    }

    // The third-person camera centers the player, so the reticle (screen center) sits on
    // the player's own body and distant lamps are hard to aim at. A positive ScreenPosition.y
    // lowers the player so the reticle passes just above the body; a negative value aims
    // at the ground (measured: -0.3 pointed about 19 degrees down at the floor).
    static void ConfigureAimCamera()
    {
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Name != "CinemachineRotationComposer") continue;

            var so = new SerializedObject(mb);
            var screenPos = so.FindProperty("Composition.ScreenPosition");
            var centerOnActivate = so.FindProperty("CenterOnActivate");
            if (screenPos != null) screenPos.vector2Value = new Vector2(0f, 0.2f);   // Positive moves the body down (0=center, ±0.5=edge)
            if (centerOnActivate != null) centerOnActivate.boolValue = false;        // Do not recenter on activation
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void AddToBuildSettings(string scenePath)
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (scenes.Exists(s => s.path == scenePath)) return;
        scenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------
    static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;
        go.layer = EnvLayer;
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    static void Crate(Transform parent, Vector3 xz, StageMaterials.Mats m, bool stacked = false)
    {
        const float size = 1.2f;
        float y = stacked ? size * 0.5f + size : size * 0.5f;
        Box(parent, stacked ? "Crate (stacked)" : "Crate",
            new Vector3(xz.x, y, xz.y), Vector3.one * size, m.Crate);
    }

    // Lamp light. intensity/range stay small so the light pools do not overlap,
    // which leaves dark routes between them.
    static void Lamp(Transform parent, StageMaterials.Mats m, float x, float z, float intensity, float range)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LampPrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning($"[StageBuilder] Street lamp prefab not found: {LampPrefabPath}");
            return;
        }
        var lamp = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        lamp.transform.position = new Vector3(x, 0f, z);
        lamp.transform.rotation = Quaternion.Euler(0f, Random.Range(0, 4) * 90f, 0f);

        var bulb = lamp.transform.Find("Bulb");
        var light = lamp.GetComponentInChildren<Light>();
        if (light != null)
        {
            // Put the light at bulb height (in the prefab the Point Light is a child of Bulb,
            // y=2.4 from the root). This also snaps it to the bulb if it sat on the ground.
            if (bulb != null) light.transform.position = bulb.position;

            light.intensity = intensity;
            light.range = range;
        }

        // Add a hitbox to the bulb so a kunai can smash it.
        // (the prefab's Bulb was visual only and had no collider)
        if (bulb != null && bulb.GetComponent<Collider>() == null)
        {
            var bulbCollider = bulb.gameObject.AddComponent<SphereCollider>();
            bulbCollider.radius = 0.8f;   // Bulb scale is 0.4, so the real radius is about 0.32 m
            bulb.gameObject.layer = BreakableLayer;
        }

        // The post comes from StreetLamp.prefab (hand-placed lamps look the same).
        // Only fill in ground-to-bulb when an older prefab is missing the post.
        // On the Environment layer it acts as a NavMesh obstacle, a kunai target and
        // a ShadowUtility occluder.
        if (lamp.transform.Find("Post") == null)
        {
            float bulbY = bulb != null ? bulb.localPosition.y : 2.4f;
            float bulbRadius = bulb != null ? bulb.localScale.y * 0.5f : 0.2f;
            float postTop = Mathf.Max(0.1f, bulbY - bulbRadius);

            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);   // includes a CapsuleCollider
            post.name = "Post";
            post.layer = EnvLayer;
            post.transform.SetParent(lamp.transform, false);
            post.transform.localPosition = new Vector3(0f, postTop * 0.5f, 0f);
            post.transform.localScale = new Vector3(0.18f, postTop * 0.5f, 0.18f);   // 0.18 m diameter
            post.GetComponent<Renderer>().sharedMaterial = m.LampPost;
        }
    }
}

/// <summary>Creates the stage materials under Assets/Materials/Stage.</summary>
public static class StageMaterials
{
    public struct Mats
    {
        public Material Ground, Road, Wall, Crate, Guard, Goal, LampPost;
        public Material NinjaCloth, NinjaWrap, NinjaSkin, NinjaScarf, NinjaSteel;
    }

    const string Folder = "Assets/Materials/Stage";

    public static Mats Create()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Materials", "Stage");

        return new Mats
        {
            Ground = Get("StageGround", new Color(0.13f, 0.14f, 0.16f), 0.12f),
            Road = Get("StageRoad", new Color(0.09f, 0.10f, 0.12f), 0.05f),
            Wall = Get("StageWall", new Color(0.26f, 0.25f, 0.24f), 0.08f),
            Crate = Get("StageCrate", new Color(0.38f, 0.27f, 0.16f), 0.1f),
            Guard = Get("StageGuard", new Color(0.42f, 0.14f, 0.16f), 0.2f),
            Goal = Get("StageGoal", new Color(0.35f, 0.95f, 0.55f), 0.4f, true),
            LampPost = Get("StageLampPost", new Color(0.14f, 0.14f, 0.16f), 0.55f),

            // Player (ninja). Slightly brighter indigo than the ground (0.13) so the silhouette reads in the dark.
            NinjaCloth = Get("NinjaCloth", new Color(0.16f, 0.17f, 0.22f), 0.12f),
            NinjaWrap = Get("NinjaWrap", new Color(0.26f, 0.27f, 0.32f), 0.10f),
            NinjaSkin = Get("NinjaSkin", new Color(0.52f, 0.39f, 0.32f), 0.25f),
            NinjaScarf = Get("NinjaScarf", new Color(0.42f, 0.07f, 0.09f), 0.18f),
            NinjaSteel = Get("NinjaSteel", new Color(0.30f, 0.31f, 0.35f), 0.60f),
        };
    }

    static Material Get(string name, Color color, float smoothness, bool emissive = false)
    {
        string path = $"{Folder}/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader) { name = name };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (emissive)
        {
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * 1.4f);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
