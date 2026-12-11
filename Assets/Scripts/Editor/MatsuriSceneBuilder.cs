using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class MatsuriSceneBuilder
{
    // ---------------------------------------------------------------- paths

    const string RootDir = "Assets";
    const string MatDir = RootDir + "/Materials";
    const string TexDir = RootDir + "/Textures";
    const string PrefabDir = RootDir + "/Prefabs";
    const string SettingsDir = RootDir + "/Settings";
    const string SceneDir = RootDir + "/Scenes";
    const string ScenePath = SceneDir + "/MatsuriNight.unity";

    // ---------------------------------------------------------------- static flags

    // Scenery that never moves
    const StaticEditorFlags FullStatic =
        StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic |
        StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccluderStatic |
        StaticEditorFlags.OccludeeStatic;

    // Things that sway
    const StaticEditorFlags MovingProp = StaticEditorFlags.ReflectionProbeStatic;

    // People and other moving things
    const StaticEditorFlags Dynamic = 0;

    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static Texture2D softTex, trailTex, smokeTex, stripeTex, cobbleAlbedo, cobbleNormal;
    static System.Random rng;

    static readonly Color WarmLight = new Color(1f, 0.62f, 0.32f);
    static readonly Color WarmWhiteLight = new Color(1f, 0.82f, 0.6f);

    static readonly Vector3 PondCenter = new Vector3(12.5f, 0f, 46f);

    enum StallKind { Takoyaki, KingyoSukui, Kakigori, Yakisoba, RingoAme, Mask, Yakitori, YoYoTsuri }

    // ================================================================ MENU ITEMS

    [MenuItem("Tools/Matsuri/1. Build Matsuri Scene", priority = 1)]
    public static void BuildScene()
    {
        if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
        {
            EditorUtility.DisplayDialog("Matsuri Builder",
                "This project is not using URP. Create the project with the Universal 3D (URP) template.", "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog("Matsuri Builder",
                "This makes a NEW scene at " + ScenePath + " and replaces it if it already exists.\n\nContinue?",
                "Build", "Cancel")) return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EnsureFolders();
        rng = new System.Random(7);
        mats.Clear();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        EditorUtility.DisplayProgressBar("Matsuri Builder", "Making textures...", 0.1f);
        CreateTextures();
        CreateCobbleTextures();
        CreateMaterials();
        ConfigurePipeline();

        EditorUtility.DisplayProgressBar("Matsuri Builder", "Building the festival...", 0.4f);
        var root = new GameObject("MATSURI").transform;

        Light moon = BuildMoonAndSky(Group("Lighting", root, Vector3.zero));
        BuildGroundAndPaths(Group("Environment", root, Vector3.zero));
        BuildStreet(Group("Street", root, Vector3.zero));
        BuildTorii(Group("Torii", root, new Vector3(0f, 0f, 33f)));
        BuildShrineGrounds(Group("ShrineGrounds", root, Vector3.zero));
        BuildPond(Group("Pond", root, PondCenter));

        EditorUtility.DisplayProgressBar("Matsuri Builder", "Growing the forest...", 0.6f);
        BuildForest(Group("Forest", root, Vector3.zero));
        BuildPeople(Group("People", root, Vector3.zero));
        BuildProbes(Group("Probes", root, Vector3.zero));
        BuildAmbientFX(Group("AmbientFX", root, Vector3.zero));

        EditorUtility.DisplayProgressBar("Matsuri Builder", "Making fireworks...", 0.8f);
        BuildFireworks(Group("Fireworks", root, Vector3.zero));
        BuildPostProcessing(root);
        GameObject player = BuildPlayer();

        RenderSettings.sun = moon;
        CreateLightingSettings();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        EditorUtility.ClearProgressBar();

        Selection.activeGameObject = player;

        EditorUtility.DisplayDialog("Matsuri Builder",
            "Scene built and saved!\n\nNext: Tools > Matsuri > 2. Bake Lighting (Draft, fast).\n" +
            "Then press Play and walk through the torii gate to start the fireworks.", "OK");
    }

    [MenuItem("Tools/Matsuri/2. Bake Lighting (Draft, fast)", priority = 2)]
    public static void BakeDraft() => Bake(false);

    [MenuItem("Tools/Matsuri/3. Bake Lighting (Final, for the video)", priority = 3)]
    public static void BakeFinal() => Bake(true);

    static void Bake(bool final)
    {
        if (!Lightmapping.TryGetLightingSettings(out LightingSettings ls) || ls == null)
            ls = CreateLightingSettings();

        ls.lightmapResolution = final ? 10f : 3f;
        ls.lightmapMaxSize = final ? 2048 : 1024;
        ls.directSampleCount = final ? 32 : 8;
        ls.indirectSampleCount = final ? 256 : 32;
        ls.environmentSampleCount = final ? 256 : 32;
        EditorUtility.SetDirty(ls);

        Lightmapping.BakeAsync();
        Debug.Log("[Matsuri] Baking started (" + (final ? "FINAL" : "DRAFT") + "). Progress shows in the bottom-right corner.");
    }

    // ================================================================ SETUP

    static void EnsureFolders()
    {
        foreach (var sub in new[] { "Materials", "Textures", "Prefabs", "Settings", "Scenes" })
            MakeFolder(RootDir, sub);
    }

    static void MakeFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    static void ConfigurePipeline()
    {
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) return;
        urp.supportsHDR = true;
        urp.maxAdditionalLightsCount = 8;
        EditorUtility.SetDirty(urp);
    }

    static LightingSettings CreateLightingSettings()
    {
        var ls = new LightingSettings
        {
            name = "MatsuriLighting",
            bakedGI = true,
            realtimeGI = false,
            lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
            mixedBakeMode = MixedLightingMode.Shadowmask,
            lightmapResolution = 3f,
            lightmapMaxSize = 1024,
            directSampleCount = 8,
            indirectSampleCount = 32,
            environmentSampleCount = 32,
            maxBounces = 2,
            ao = true,
            aoMaxDistance = 1f
        };
        AssetDatabase.CreateAsset(ls, SettingsDir + "/MatsuriLighting.lighting");
        Lightmapping.lightingSettings = ls;
        return ls;
    }

    // ================================================================ TEXTURES

    static void CreateTextures()
    {
        // Soft glowing dot with a bright core
        softTex = MakeTex("T_SoftDot", 64, 64, (u, v) =>
        {
            float r = Dist(u, v);
            float glow = Mathf.Pow(Mathf.Clamp01(1f - r), 2f);
            float core = Mathf.Clamp01(1f - r * 3f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(glow + core));
        });

        trailTex = MakeTex("T_Trail", 8, 32, (u, v) =>
        {
            float a = 1f - Mathf.Abs(v * 2f - 1f);
            return new Color(1f, 1f, 1f, a * a);
        });

        // Puffy noisy smoke blob
        smokeTex = MakeTex("T_Smoke", 128, 128, (u, v) =>
        {
            float falloff = Mathf.SmoothStep(1f, 0f, Dist(u, v));
            float n = Mathf.PerlinNoise(u * 4f + 3.1f, v * 4f + 7.3f) * 0.6f + Mathf.PerlinNoise(u * 9f, v * 9f) * 0.4f;
            return new Color(1f, 1f, 1f, Mathf.Clamp01(falloff * (0.35f + n)));
        });

        // Red and white stripes for stall awnings
        stripeTex = MakeTex("T_AwningStripes", 2, 2,
            (u, v) => u < 0.5f ? new Color(0.8f, 0.1f, 0.1f) : new Color(0.95f, 0.93f, 0.88f),
            TextureWrapMode.Repeat, FilterMode.Point, false);
    }

    static float Dist(float u, float v) =>
        Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;

    static Texture2D MakeTex(string name, int w, int h, System.Func<float, float, Color> pixel,
        TextureWrapMode wrap = TextureWrapMode.Clamp, FilterMode filter = FilterMode.Bilinear, bool mips = true)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, mips) { name = name, wrapMode = wrap, filterMode = filter };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                t.SetPixel(x, y, pixel((x + 0.5f) / w, (y + 0.5f) / h));
        t.Apply(mips);
        AssetDatabase.CreateAsset(t, TexDir + "/" + name + ".asset");
        return t;
    }

    static void CreateCobbleTextures()
    {
        const int size = 256, cells = 8;
        float cell = size / (float)cells;
        var pts = new Vector2[cells, cells];
        var shade = new float[cells, cells];
        var mix = new float[cells, cells];
        for (int i = 0; i < cells; i++)
            for (int j = 0; j < cells; j++)
            {
                pts[i, j] = new Vector2((i + Rand(0.2f, 0.8f)) * cell, (j + Rand(0.2f, 0.8f)) * cell);
                shade[i, j] = Rand(0.75f, 1.1f);
                mix[i, j] = Rand(0f, 1f);
            }

        var height = new float[size, size];
        var albedo = new Color[size * size];
        var mortar = new Color(0.07f, 0.065f, 0.06f);
        var stoneA = new Color(0.42f, 0.4f, 0.37f);
        var stoneB = new Color(0.34f, 0.36f, 0.4f);

        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int cx = (int)(x / cell), cy = (int)(y / cell);
                float f1 = float.MaxValue, f2 = float.MaxValue;
                int bi = 0, bj = 0;
                var p = new Vector2(x + 0.5f, y + 0.5f);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int ii = cx + dx, jj = cy + dy;
                        int wi = (ii % cells + cells) % cells, wj = (jj % cells + cells) % cells;
                        Vector2 q = pts[wi, wj] + new Vector2((ii - wi) * cell, (jj - wj) * cell);
                        float d = Vector2.Distance(p, q);
                        if (d < f1) { f2 = f1; f1 = d; bi = wi; bj = wj; }
                        else if (d < f2) f2 = d;
                    }

                float stoneMask = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((f2 - f1 - 1.5f) / 5f));
                float dome = Mathf.Clamp01(1f - f1 / (cell * 0.8f));
                height[x, y] = stoneMask * (0.55f + 0.45f * Mathf.Sqrt(dome));

                float noise = Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.15f;
                Color stone = Color.Lerp(stoneA, stoneB, mix[bi, bj]) * shade[bi, bj] * (0.9f + noise);
                stone.a = 1f;
                albedo[y * size + x] = Color.Lerp(mortar, stone, stoneMask);
            }

        var albedoTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        albedoTex.SetPixels(albedo);
        albedoTex.Apply();
        cobbleAlbedo = SavePng(albedoTex, "T_Cobble_Albedo", false);

        var normalTex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        const float strength = 5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float hl = height[(x - 1 + size) % size, y], hr = height[(x + 1) % size, y];
                float hd = height[x, (y - 1 + size) % size], hu = height[x, (y + 1) % size];
                var n = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                normalTex.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
            }
        normalTex.Apply();
        cobbleNormal = SavePng(normalTex, "T_Cobble_Normal", true);
    }

    static Texture2D SavePng(Texture2D tex, string name, bool isNormalMap)
    {
        string path = TexDir + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.sRGBTexture = !isNormalMap;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================================================================ MATERIALS

    static Material M(string name) => mats[name];

    static readonly string[] YukataNames = { "Yukata_Indigo", "Yukata_Pink", "Yukata_White", "Yukata_Red", "Yukata_Yellow", "Yukata_Sky", "Yukata_Purple" };
    static readonly string[] ObiNames = { "Obi_Red", "Obi_Yellow", "Obi_Black" };

    static void CreateMaterials()
    {
        Lit("Ground", new Color(0.09f, 0.075f, 0.065f), 0.15f);
        Lit("Earth", new Color(0.11f, 0.09f, 0.07f), 0.2f);
        Lit("Stone", new Color(0.42f, 0.41f, 0.38f), 0.15f);
        Lit("MossyStone", new Color(0.32f, 0.35f, 0.29f), 0.15f);
        Lit("Moss", new Color(0.12f, 0.24f, 0.08f), 0.1f);
        Lit("Wood", new Color(0.32f, 0.2f, 0.11f), 0.3f);
        Lit("WoodLight", new Color(0.48f, 0.36f, 0.24f), 0.3f);
        Lit("WoodDark", new Color(0.12f, 0.07f, 0.04f), 0.25f);
        Lit("Vermilion", new Color(0.8f, 0.16f, 0.06f), 0.45f);
        Lit("ShrineRed", new Color(0.62f, 0.12f, 0.08f), 0.35f);
        Lit("Plaster", new Color(0.72f, 0.7f, 0.65f), 0.15f);
        Lit("DarkTeal", new Color(0.05f, 0.14f, 0.14f), 0.4f);
        Lit("Gold", new Color(1f, 0.75f, 0.3f), 0.7f, 1f);
        Lit("Black", new Color(0.03f, 0.03f, 0.03f), 0.3f);
        Lit("RoofCopper", new Color(0.13f, 0.3f, 0.27f), 0.55f, 0.4f);
        Lit("Rope", new Color(0.75f, 0.65f, 0.45f), 0.1f);
        Lit("Paper", new Color(0.95f, 0.95f, 0.92f), 0.1f);
        Lit("ClothIndigo", new Color(0.08f, 0.12f, 0.35f), 0.1f);
        Lit("ClothRed", new Color(0.7f, 0.08f, 0.08f), 0.1f);
        Lit("ClothWhite", new Color(0.85f, 0.84f, 0.8f), 0.1f);
        Lit("Water", new Color(0.005f, 0.01f, 0.02f), 0.97f);
        Lit("Rock", new Color(0.25f, 0.25f, 0.27f), 0.3f);
        Lit("CedarLeaves", new Color(0.03f, 0.1f, 0.06f), 0.1f);
        Lit("Leaves", new Color(0.05f, 0.16f, 0.08f), 0.1f);
        Lit("BushA", new Color(0.06f, 0.2f, 0.08f), 0.15f);
        Lit("BushB", new Color(0.1f, 0.24f, 0.06f), 0.15f);
        Lit("Fern", new Color(0.14f, 0.32f, 0.08f), 0.2f);
        Lit("Trunk", new Color(0.15f, 0.1f, 0.07f), 0.2f);
        Lit("MetalGrill", new Color(0.2f, 0.2f, 0.22f), 0.65f, 1f);
        Lit("GlassBottle", new Color(0.35f, 0.75f, 0.85f), 0.95f, 0.1f);
        Lit("TubWater", new Color(0.1f, 0.35f, 0.55f), 0.95f);
        Lit("Goldfish", new Color(1f, 0.35f, 0.05f), 0.6f);
        Lit("Food", new Color(0.55f, 0.3f, 0.12f), 0.4f);
        Lit("Meat", new Color(0.4f, 0.18f, 0.07f), 0.55f);
        Lit("ShavedIce", new Color(0.95f, 0.95f, 1f), 0.3f);
        Lit("Syrup", new Color(0.9f, 0.1f, 0.3f), 0.6f);
        Lit("CandyApple", new Color(0.75f, 0.02f, 0.04f), 0.96f);
        Lit("Foam", new Color(0.92f, 0.92f, 0.9f), 0.1f);
        Lit("BalloonPink", new Color(1f, 0.45f, 0.7f), 0.75f);
        Lit("BalloonYellow", new Color(1f, 0.85f, 0.25f), 0.75f);
        Lit("BalloonBlue", new Color(0.3f, 0.6f, 1f), 0.75f);
        Lit("BalloonGreen", new Color(0.4f, 0.9f, 0.4f), 0.75f);
        Lit("MaskWhite", new Color(0.95f, 0.93f, 0.88f), 0.5f);
        Lit("MaskRed", new Color(0.8f, 0.1f, 0.08f), 0.5f);
        Lit("MaskOrange", new Color(1f, 0.6f, 0.2f), 0.5f);
        Lit("MaskBlue", new Color(0.2f, 0.45f, 0.9f), 0.5f);

        Lit("Skin", new Color(0.95f, 0.8f, 0.68f), 0.25f);
        Lit("Hair", new Color(0.05f, 0.04f, 0.04f), 0.4f);
        Lit("Yukata_Indigo", new Color(0.1f, 0.14f, 0.4f), 0.2f);
        Lit("Yukata_Pink", new Color(0.95f, 0.55f, 0.65f), 0.2f);
        Lit("Yukata_White", new Color(0.9f, 0.88f, 0.82f), 0.2f);
        Lit("Yukata_Red", new Color(0.75f, 0.12f, 0.12f), 0.2f);
        Lit("Yukata_Yellow", new Color(0.95f, 0.8f, 0.3f), 0.2f);
        Lit("Yukata_Sky", new Color(0.45f, 0.7f, 0.9f), 0.2f);
        Lit("Yukata_Purple", new Color(0.45f, 0.3f, 0.6f), 0.2f);
        Lit("Obi_Red", new Color(0.8f, 0.1f, 0.1f), 0.3f);
        Lit("Obi_Yellow", new Color(1f, 0.8f, 0.2f), 0.3f);
        Lit("Obi_Black", new Color(0.05f, 0.05f, 0.06f), 0.3f);
        Lit("Happi", new Color(0.07f, 0.1f, 0.3f), 0.2f);
        Unlit("Silhouette", new Color(0.015f, 0.015f, 0.025f));

        var awning = Lit("Awning", Color.white, 0.2f);
        awning.SetTexture("_BaseMap", stripeTex);
        awning.SetTextureScale("_BaseMap", new Vector2(6f, 1f));

        Cobble("Cobble_Street", 5f, 34f);
        Cobble("Cobble_ShrinePath", 3.4f, 17f);
        Cobble("Cobble_Plaza", 16f, 6.5f);

        Emissive("LanternRed", new Color(0.8f, 0.1f, 0.06f), new Color(1f, 0.25f, 0.1f), 3f);
        Emissive("LanternWhite", new Color(0.95f, 0.9f, 0.8f), new Color(1f, 0.75f, 0.45f), 2.5f);
        Emissive("ToroFire", new Color(1f, 0.8f, 0.5f), new Color(1f, 0.6f, 0.3f), 6f);
        Emissive("Coals", new Color(0.3f, 0.05f, 0f), new Color(1f, 0.35f, 0.05f), 4f);
        Emissive("SignOrange", new Color(1f, 0.6f, 0.2f), new Color(1f, 0.55f, 0.15f), 2.2f);
        Emissive("SignCyan", new Color(0.3f, 0.8f, 1f), new Color(0.2f, 0.8f, 1f), 2f);
        Emissive("SignPink", new Color(1f, 0.5f, 0.75f), new Color(1f, 0.4f, 0.7f), 2f);
        Emissive("SignYellow", new Color(1f, 0.9f, 0.3f), new Color(1f, 0.85f, 0.2f), 2f);
        Emissive("SignRed", new Color(1f, 0.3f, 0.25f), new Color(1f, 0.2f, 0.15f), 2.2f);
        Emissive("SignPurple", new Color(0.7f, 0.4f, 1f), new Color(0.6f, 0.35f, 1f), 2f);
        Emissive("SignGreen", new Color(0.4f, 1f, 0.5f), new Color(0.3f, 1f, 0.45f), 2f);

        ParticleMat("P_Spark", softTex, Color.white * 3f, true, false);
        ParticleMat("P_Trail", trailTex, Color.white * 2.5f, true, false);
        ParticleMat("P_Glow", softTex, Color.white * 5f, true, false);
        ParticleMat("P_Water", softTex, new Color(0.6f, 0.8f, 1f) * 0.7f, true, false);
        ParticleMat("P_Smoke", smokeTex, Color.white, false, true);
    }

    static Material Lit(string name, Color baseColor, float smoothness, float metallic = 0f)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", baseColor);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        return Save(name, m);
    }

    static Material Unlit(string name, Color color)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor", color);
        return Save(name, m);
    }

    static Material Cobble(string name, float widthMeters, float lengthMeters)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetTexture("_BaseMap", cobbleAlbedo);
        m.SetColor("_BaseColor", Color.white);
        m.SetTextureScale("_BaseMap", new Vector2(widthMeters / 1.6f, lengthMeters / 1.6f));
        m.SetTexture("_BumpMap", cobbleNormal);
        m.SetFloat("_BumpScale", 1f);
        m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_Smoothness", 0.45f);
        m.SetFloat("_Metallic", 0f);
        return Save(name, m);
    }

    static Material Emissive(string name, Color baseColor, Color emission, float intensity)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", baseColor);
        m.SetFloat("_Smoothness", 0.3f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission * intensity);
        // Static emissive objects
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        return Save(name, m);
    }

    static Material ParticleMat(string name, Texture tex, Color tint, bool additive, bool lit)
    {
        var shader = Shader.Find(lit ? "Universal Render Pipeline/Particles/Simple Lit"
                                     : "Universal Render Pipeline/Particles/Unlit");
        var m = new Material(shader);
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", tint);

        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        return Save(name, m);
    }

    static Material Save(string name, Material m)
    {
        m.name = name;
        AssetDatabase.CreateAsset(m, MatDir + "/" + name + ".mat");
        mats[name] = m;
        return m;
    }

    // ================================================================ GENERIC HELPERS

    static Transform Group(string name, Transform parent, Vector3 localPos, Vector3 euler = default)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localEulerAngles = euler;
        return go.transform;
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale,
        Material mat, StaticEditorFlags flags = FullStatic, Vector3 euler = default, bool keepCollider = true)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        GameObjectUtility.SetStaticEditorFlags(go, flags);
        return go;
    }

    // A thin cylinder
    static GameObject Segment(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Material mat,
        bool box = false, StaticEditorFlags flags = FullStatic)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        var go = Prim(box ? PrimitiveType.Cube : PrimitiveType.Cylinder, name, parent, (a + b) * 0.5f,
            box ? new Vector3(thickness, thickness, len) : new Vector3(thickness, len * 0.5f, thickness),
            mat, flags, default, false);
        go.transform.localRotation = box
            ? Quaternion.LookRotation(d.normalized, Vector3.up)
            : Quaternion.FromToRotation(Vector3.up, d.normalized);
        return go;
    }

    // Plants, far rocks and trees
    static GameObject Nature(GameObject go)
    {
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) r.receiveGI = ReceiveGI.LightProbes;
        return go;
    }

    static Light AddLight(string name, Transform parent, LightType type, Vector3 localPos, Color color,
        float intensity, float range, LightmapBakeType bakeType, Vector3 euler = default, float spotAngle = 60f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localEulerAngles = euler;
        var l = go.AddComponent<Light>();
        l.type = type;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.lightmapBakeType = bakeType;
        l.shadows = bakeType == LightmapBakeType.Realtime ? LightShadows.None : LightShadows.Soft;
        if (type == LightType.Spot)
        {
            l.spotAngle = spotAngle;
            l.innerSpotAngle = spotAngle * 0.6f;
        }
        return l;
    }

    static float Rand(float min, float max) => min + (float)rng.NextDouble() * (max - min);
    static int RandInt(int maxExclusive) => rng.Next(maxExclusive);

    // ================================================================ MOON + SKY

    static Light BuildMoonAndSky(Transform parent)
    {
        var moon = AddLight("Moonlight (Directional, Mixed)", parent, LightType.Directional, Vector3.zero,
            new Color(0.55f, 0.65f, 1f), 0.35f, 10f, LightmapBakeType.Mixed, new Vector3(25f, 200f, 0f));

        var sky = new Material(Shader.Find("Skybox/Procedural"));
        sky.SetFloat("_SunDisk", 1f);
        sky.DisableKeyword("_SUNDISK_NONE");
        sky.DisableKeyword("_SUNDISK_HIGH_QUALITY");
        sky.EnableKeyword("_SUNDISK_SIMPLE");
        sky.SetFloat("_SunSize", 0.035f);
        sky.SetFloat("_SunSizeConvergence", 8f);
        sky.SetFloat("_AtmosphereThickness", 0.35f);
        sky.SetColor("_SkyTint", new Color(0.25f, 0.3f, 0.6f));
        sky.SetColor("_GroundColor", new Color(0.03f, 0.03f, 0.05f));
        sky.SetFloat("_Exposure", 0.06f);
        Save("Sky_Night", sky);

        RenderSettings.skybox = sky;

        // Dark blue night ambient light
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.05f, 0.07f, 0.15f);
        RenderSettings.ambientEquatorColor = new Color(0.04f, 0.04f, 0.08f);
        RenderSettings.ambientGroundColor = new Color(0.02f, 0.02f, 0.03f);

        // Light fog for depth
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.006f;
        RenderSettings.fogColor = new Color(0.04f, 0.05f, 0.1f);

        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        return moon;
    }

    // ================================================================ GROUND + PATHS

    static void BuildGroundAndPaths(Transform parent)
    {
        var ground = Prim(PrimitiveType.Plane, "Ground", parent, new Vector3(0f, 0f, 30f), new Vector3(14f, 1f, 14f), M("Ground"));
        SetLightmapScale(ground, 0.2f);

        Prim(PrimitiveType.Plane, "StreetPath (cobblestone)", parent, new Vector3(0f, 0.015f, 15f), new Vector3(0.5f, 1f, 3.4f), M("Cobble_Street"));
        Prim(PrimitiveType.Plane, "ShrinePath (cobblestone)", parent, new Vector3(0f, 0.015f, 41.5f), new Vector3(0.34f, 1f, 1.7f), M("Cobble_ShrinePath"));
        Prim(PrimitiveType.Plane, "ShrinePlaza (cobblestone)", parent, new Vector3(0f, 0.02f, 53.25f), new Vector3(1.6f, 1f, 0.65f), M("Cobble_Plaza"));
    }

    static void SetLightmapScale(GameObject go, float scale)
    {
        var so = new SerializedObject(go.GetComponent<Renderer>());
        var prop = so.FindProperty("m_ScaleInLightmap");
        if (prop != null)
        {
            prop.floatValue = scale;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ================================================================ STREET

    static readonly float[] StallZ = { 3f, 9f, 15f, 21f };

    static void BuildStreet(Transform street)
    {
        BuildLanternZigZag(Group("LanternStrings (zig-zag)", street, Vector3.zero));

        // 8 stalls, 4 per side
        var stalls = Group("Stalls", street, Vector3.zero);
        var left = new[] { StallKind.Takoyaki, StallKind.Kakigori, StallKind.RingoAme, StallKind.Mask };
        var right = new[] { StallKind.KingyoSukui, StallKind.Yakisoba, StallKind.Yakitori, StallKind.YoYoTsuri };
        for (int i = 0; i < 4; i++)
        {
            BuildStall(stalls, new Vector3(-4.3f, 0f, StallZ[i]), 90f, left[i]);
            BuildStall(stalls, new Vector3(4.3f, 0f, StallZ[i]), -90f, right[i]);
        }

        var ishidoro = Group("Ishidoro (street)", street, Vector3.zero);
        foreach (float z in new[] { 6f, 12f, 18f, 24f, 30f })
            foreach (float x in new[] { -3.6f, 3.6f })
                BuildToro(ishidoro, new Vector3(x, 0f, z), 1f, 3.5f, 6f);

        // Nobori flags near the end of the street
        var flags = Group("NoboriFlags", street, Vector3.zero);
        BuildNobori(flags, new Vector3(-4.8f, 0f, 26.5f), M("ClothIndigo"));
        BuildNobori(flags, new Vector3(4.8f, 0f, 27f), M("ClothRed"));
        BuildNobori(flags, new Vector3(-4.8f, 0f, 28.5f), M("ClothWhite"));
        BuildNobori(flags, new Vector3(4.8f, 0f, 29f), M("ClothIndigo"));
    }

    static void BuildLanternZigZag(Transform parent)
    {
        // Tall poles on both edges of the street every 6 m
        const float poleX = 2.7f, ropeY = 4.3f;
        var lights = Group("LanternLights (Baked)", parent, Vector3.zero);

        for (int i = 0; i <= 5; i++)
        {
            float z = i * 6f;
            foreach (float x in new[] { -poleX, poleX })
                Prim(PrimitiveType.Cylinder, "Pole", parent, new Vector3(x, 2.3f, z), new Vector3(0.14f, 2.3f, 0.14f), M("WoodDark"));
        }

        int n = 0;
        for (int i = 0; i < 5; i++)
        {
            float xStart = i % 2 == 0 ? -poleX : poleX;
            var a = new Vector3(xStart, ropeY, i * 6f);
            var b = new Vector3(-xStart, ropeY, (i + 1) * 6f);
            Segment(parent, "Rope", a, b, 0.03f, M("Rope"), true);

            for (int k = 1; k <= 4; k++, n++)
            {
                Vector3 p = Vector3.Lerp(a, b, k / 5f);
                bool red = n % 2 == 0;
                HangingLantern(parent, p, M(red ? "LanternRed" : "LanternWhite"), 0.9f, "Chochin_" + n.ToString("00"));
                AddLight("LanternLight_" + n.ToString("00"), lights, LightType.Point, p + Vector3.down * 0.45f,
                    red ? WarmLight : WarmWhiteLight, 1.5f, 6f, LightmapBakeType.Baked);
            }
        }
    }

    static void HangingLantern(Transform parent, Vector3 hangPoint, Material body, float size, string name)
    {
        // The pivot is where the string is tied
        var pivot = Group(name, parent, hangPoint);
        Prim(PrimitiveType.Cylinder, "String", pivot, new Vector3(0f, -0.1f * size, 0f), new Vector3(0.01f, 0.1f * size, 0.01f), M("Black"), MovingProp, default, false);
        Prim(PrimitiveType.Cylinder, "CapTop", pivot, new Vector3(0f, -0.2f * size, 0f), new Vector3(0.22f, 0.03f, 0.22f) * size, M("Black"), MovingProp, default, false);
        Prim(PrimitiveType.Sphere, "Body", pivot, new Vector3(0f, -0.45f * size, 0f), new Vector3(0.4f, 0.5f, 0.4f) * size, body, MovingProp, default, false);
        Prim(PrimitiveType.Cylinder, "CapBottom", pivot, new Vector3(0f, -0.7f * size, 0f), new Vector3(0.22f, 0.03f, 0.22f) * size, M("Black"), MovingProp, default, false);

        var sway = pivot.gameObject.AddComponent<LanternSway>();
        sway.angle = 4f;
        sway.speed = 1.2f;
    }

    static void BuildStall(Transform parent, Vector3 pos, float yRot, StallKind kind)
    {
        // Built facing +Z, then rotated toward the street
        var s = Group("Stall_" + kind, parent, pos, new Vector3(0f, yRot, 0f));

        Prim(PrimitiveType.Cube, "Counter", s, new Vector3(0f, 0.5f, 0.45f), new Vector3(2.6f, 1f, 0.8f), M("Wood"));
        Prim(PrimitiveType.Cube, "BackTable", s, new Vector3(0f, 0.45f, -0.6f), new Vector3(2.6f, 0.9f, 0.6f), M("WoodDark"));
        foreach (float x in new[] { -1.25f, 1.25f })
            foreach (float z in new[] { -0.85f, 0.85f })
                Prim(PrimitiveType.Cube, "Post", s, new Vector3(x, 1.6f, z), new Vector3(0.1f, 3.2f, 0.1f), M("WoodDark"));

        Prim(PrimitiveType.Cube, "Awning", s, new Vector3(0f, 2.75f, 0.05f), new Vector3(3f, 0.08f, 2.2f), M("Awning"), FullStatic, new Vector3(8f, 0f, 0f));

        string sign;
        switch (kind)
        {
            case StallKind.Takoyaki: sign = "SignOrange"; break;
            case StallKind.KingyoSukui: sign = "SignCyan"; break;
            case StallKind.Kakigori: sign = "SignPink"; break;
            case StallKind.Yakisoba: sign = "SignYellow"; break;
            case StallKind.RingoAme: sign = "SignRed"; break;
            case StallKind.Mask: sign = "SignPurple"; break;
            case StallKind.Yakitori: sign = "SignOrange"; break;
            default: sign = "SignGreen"; break;
        }
        Prim(PrimitiveType.Cube, "SignBoard (emissive)", s, new Vector3(0f, 3.0f, 0.92f), new Vector3(1.9f, 0.45f, 0.08f), M(sign));

        // Noren curtain at the front edge, sways in the breeze
        var noren = Group("NorenPivot", s, new Vector3(0f, 2.55f, 1.02f));
        Prim(PrimitiveType.Cube, "Noren", noren, new Vector3(0f, -0.25f, 0f), new Vector3(2.5f, 0.5f, 0.03f),
            M((int)kind % 2 == 0 ? "ClothIndigo" : "ClothWhite"), MovingProp, default, false);
        var sw = noren.gameObject.AddComponent<LanternSway>();
        sw.angle = 2.5f;
        sw.speed = 0.9f;

        HangingLantern(s, new Vector3(-1.35f, 2.55f, 1.05f), M("LanternRed"), 0.8f, "Chochin_StallL");
        HangingLantern(s, new Vector3(1.35f, 2.55f, 1.05f), M("LanternRed"), 0.8f, "Chochin_StallR");

        var items = Group("CounterItems", s, Vector3.zero);
        bool spot = false;
        switch (kind)
        {
            case StallKind.Takoyaki:
                spot = true;
                Prim(PrimitiveType.Cube, "Grill", items, new Vector3(0f, 1.03f, 0.45f), new Vector3(1.2f, 0.06f, 0.5f), M("MetalGrill"));
                for (int i = 0; i < 8; i++)
                    Prim(PrimitiveType.Sphere, "Takoyaki", items, new Vector3(-0.42f + (i % 4) * 0.28f, 1.1f, 0.33f + (i / 4) * 0.24f), Vector3.one * 0.1f, M("Food"), FullStatic, default, false);
                break;

            case StallKind.KingyoSukui:
                Prim(PrimitiveType.Cube, "Tub", items, new Vector3(0f, 1.08f, 0.45f), new Vector3(1.8f, 0.16f, 0.6f), M("TubWater"));
                for (int i = 0; i < 6; i++)
                    Prim(PrimitiveType.Sphere, "Goldfish", items, new Vector3(Rand(-0.7f, 0.7f), 1.17f, Rand(0.25f, 0.65f)), new Vector3(0.06f, 0.03f, 0.1f), M("Goldfish"), FullStatic, new Vector3(0f, Rand(0f, 360f), 0f), false);
                break;

            case StallKind.Kakigori:
                for (int i = 0; i < 3; i++)
                {
                    float x = -0.8f + i * 0.4f;
                    Prim(PrimitiveType.Cylinder, "Cup", items, new Vector3(x, 1.08f, 0.45f), new Vector3(0.14f, 0.08f, 0.14f), M("ClothWhite"), FullStatic, default, false);
                    Prim(PrimitiveType.Sphere, "ShavedIce", items, new Vector3(x, 1.2f, 0.45f), Vector3.one * 0.16f, M(i == 1 ? "ShavedIce" : "Syrup"), FullStatic, default, false);
                }
                for (int i = 0; i < 4; i++)
                    Prim(PrimitiveType.Cylinder, "RamuneBottle", items, new Vector3(0.45f + i * 0.15f, 1.12f, 0.45f), new Vector3(0.08f, 0.12f, 0.08f), M("GlassBottle"), FullStatic, default, false);
                break;

            case StallKind.Yakisoba:
                spot = true;
                Prim(PrimitiveType.Cube, "Griddle", items, new Vector3(0f, 1.03f, 0.45f), new Vector3(2f, 0.06f, 0.6f), M("MetalGrill"));
                for (int i = 0; i < 3; i++)
                    Prim(PrimitiveType.Cube, "Noodles", items, new Vector3(-0.6f + i * 0.6f, 1.09f, 0.45f), new Vector3(0.4f, 0.06f, 0.3f), M("Food"), FullStatic, new Vector3(0f, Rand(-20f, 20f), 0f), false);
                break;

            case StallKind.RingoAme:
                spot = true;
                // Rows of glossy candy apples on sticks, stuck into a foam block
                Prim(PrimitiveType.Cube, "FoamBlock", items, new Vector3(0f, 1.1f, 0.45f), new Vector3(1.8f, 0.2f, 0.45f), M("Foam"));
                for (int row = 0; row < 3; row++)
                    for (int i = 0; i < 7; i++)
                    {
                        var p = new Vector3(-0.75f + i * 0.25f, 1.2f, 0.3f + row * 0.15f);
                        Prim(PrimitiveType.Cylinder, "Stick", items, p + new Vector3(0f, 0.05f, 0f), new Vector3(0.012f, 0.05f, 0.012f), M("WoodLight"), FullStatic, default, false);
                        Prim(PrimitiveType.Sphere, "CandyApple", items, p + new Vector3(0f, 0.15f, 0f), Vector3.one * 0.11f, M("CandyApple"), FullStatic, default, false);
                    }
                break;

            case StallKind.Mask:
                // A wall of festival masks
                Prim(PrimitiveType.Cube, "MaskWall", items, new Vector3(0f, 1.75f, -0.9f), new Vector3(2.5f, 1.5f, 0.06f), M("WoodDark"));
                string[] faces = { "MaskWhite", "MaskRed", "MaskOrange", "MaskBlue", "MaskWhite" };
                for (int row = 0; row < 3; row++)
                    for (int col = 0; col < 5; col++)
                    {
                        string face = faces[(row + col) % faces.Length];
                        var p = new Vector3(-0.9f + col * 0.45f, 1.3f + row * 0.45f, -0.84f);
                        Prim(PrimitiveType.Sphere, "Mask", items, p, new Vector3(0.26f, 0.32f, 0.1f), M(face), FullStatic, default, false);
                        string accent = face == "MaskWhite" ? "MaskRed" : "Black";
                        Prim(PrimitiveType.Sphere, "EyeL", items, p + new Vector3(-0.06f, 0.04f, 0.045f), new Vector3(0.05f, 0.025f, 0.02f), M(accent), FullStatic, default, false);
                        Prim(PrimitiveType.Sphere, "EyeR", items, p + new Vector3(0.06f, 0.04f, 0.045f), new Vector3(0.05f, 0.025f, 0.02f), M(accent), FullStatic, default, false);
                    }
                break;

            case StallKind.Yakitori:
                // Long grill with glowing coals, skewers, smoke and a flickering fire light
                Prim(PrimitiveType.Cube, "Grill", items, new Vector3(0f, 1.09f, 0.45f), new Vector3(2f, 0.18f, 0.35f), M("MetalGrill"));
                var coals = Prim(PrimitiveType.Cube, "Coals (emissive)", items, new Vector3(0f, 1.19f, 0.45f), new Vector3(1.9f, 0.03f, 0.3f), M("Coals"), FullStatic, default, false);
                coals.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                for (int i = 0; i < 9; i++)
                {
                    float x = -0.8f + i * 0.2f;
                    Prim(PrimitiveType.Cylinder, "Skewer", items, new Vector3(x, 1.23f, 0.45f), new Vector3(0.012f, 0.22f, 0.012f), M("WoodLight"), FullStatic, new Vector3(90f, 0f, 0f), false);
                    for (int k = 0; k < 3; k++)
                        Prim(PrimitiveType.Cube, "Meat", items, new Vector3(x, 1.24f, 0.36f + k * 0.09f), Vector3.one * 0.05f, M("Meat"), FullStatic, default, false);
                }
                var fire = AddLight("GrillFire (Realtime, flicker)", items, LightType.Point, new Vector3(0f, 1.45f, 0.5f), new Color(1f, 0.45f, 0.15f), 1.2f, 3f, LightmapBakeType.Realtime);
                fire.gameObject.AddComponent<LightFlicker>();
                BuildGrillSmoke(items, new Vector3(0f, 1.35f, 0.45f));
                break;

            case StallKind.YoYoTsuri:
                // Tub of floating water balloons
                Prim(PrimitiveType.Cube, "Tub", items, new Vector3(0f, 1.09f, 0.45f), new Vector3(1.9f, 0.18f, 0.65f), M("TubWater"));
                string[] balloons = { "BalloonPink", "BalloonYellow", "BalloonBlue", "BalloonGreen" };
                for (int i = 0; i < 10; i++)
                    Prim(PrimitiveType.Sphere, "WaterBalloon", items, new Vector3(Rand(-0.8f, 0.8f), 1.22f, Rand(0.22f, 0.68f)), Vector3.one * 0.13f, M(balloons[i % 4]), FullStatic, default, false);
                break;
        }

        // Light over the counter
        if (spot)
            AddLight("CounterSpot (Baked)", s, LightType.Spot, new Vector3(0f, 2.45f, 0.55f), WarmWhiteLight, 6f, 5f, LightmapBakeType.Baked, new Vector3(90f, 0f, 0f), 85f);
        else
            AddLight("CounterLight (Baked)", s, LightType.Point, new Vector3(0f, 2.2f, 0.6f), WarmWhiteLight, 3f, 5f, LightmapBakeType.Baked);

        // Stall keeper behind the counter, facing the street
        Person(s, "StallKeeper", new Vector3(0f, 0f, -0.15f), 0f, false, RandInt(7), 1f, 0, false, true);
    }

    static void BuildGrillSmoke(Transform parent, Vector3 localPos)
    {
        var smoke = NewPS("GrillSmoke", parent, M("P_Smoke"));
        smoke.transform.localPosition = localPos;
        var m = smoke.main;
        m.loop = true;
        m.playOnAwake = true;
        m.prewarm = true;
        m.duration = 5f;
        m.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = new Color(0.75f, 0.75f, 0.78f, 1f);
        m.maxParticles = 40;

        var e = smoke.emission;
        e.enabled = true;
        e.rateOverTime = 5f;

        var sh = smoke.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(1.8f, 0.05f, 0.3f);
        sh.rotation = new Vector3(-90f, 0f, 0f);

        var n = smoke.noise;
        n.enabled = true;
        n.strength = 0.3f;
        n.frequency = 0.4f;

        var col = smoke.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white,
            new Vector2(0f, 0f), new Vector2(0.15f, 0.3f), new Vector2(1f, 0f)));

        var sol = smoke.sizeOverLifetime;
        sol.enabled = true;
        sol.size = Shrink(0.5f, 2.5f);
    }

    static void BuildNobori(Transform parent, Vector3 pos, Material cloth)
    {
        var f = Group("Nobori", parent, pos);
        Prim(PrimitiveType.Cylinder, "Pole", f, new Vector3(0f, 2.2f, 0f), new Vector3(0.06f, 2.2f, 0.06f), M("WoodDark"));
        var pivot = Group("FlagPivot", f, new Vector3(0f, 4.2f, 0f));
        Prim(PrimitiveType.Cube, "Flag", pivot, new Vector3(0f, -1.4f, 0.32f), new Vector3(0.03f, 2.6f, 0.55f), cloth, MovingProp, default, false);
        var sw = pivot.gameObject.AddComponent<LanternSway>();
        sw.angle = 2f;
        sw.speed = 0.8f;
    }

    // ================================================================ STONE LANTERN (ishidoro / toro)

    static void BuildToro(Transform parent, Vector3 pos, float scale, float lightIntensity, float lightRange)
    {
        var t = Group("Ishidoro", parent, pos);
        t.localScale = Vector3.one * scale;
        Prim(PrimitiveType.Cube, "Base", t, new Vector3(0f, 0.15f, 0f), new Vector3(0.8f, 0.3f, 0.8f), M("MossyStone"));
        Prim(PrimitiveType.Cylinder, "Pole", t, new Vector3(0f, 0.9f, 0f), new Vector3(0.25f, 0.6f, 0.25f), M("Stone"));
        Prim(PrimitiveType.Cube, "Platform", t, new Vector3(0f, 1.55f, 0f), new Vector3(0.7f, 0.15f, 0.7f), M("Stone"));
        var fire = Prim(PrimitiveType.Cube, "Firebox (emissive)", t, new Vector3(0f, 1.85f, 0f), new Vector3(0.5f, 0.45f, 0.5f), M("ToroFire"));
        fire.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        Prim(PrimitiveType.Cube, "Cap", t, new Vector3(0f, 2.15f, 0f), new Vector3(0.9f, 0.15f, 0.9f), M("Stone"), FullStatic, new Vector3(0f, 45f, 0f));
        Prim(PrimitiveType.Cube, "MossCap", t, new Vector3(0f, 2.23f, 0f), new Vector3(0.7f, 0.04f, 0.7f), M("Moss"), FullStatic, new Vector3(0f, 45f, 0f), false);
        Prim(PrimitiveType.Sphere, "Top", t, new Vector3(0f, 2.32f, 0f), Vector3.one * 0.25f, M("Stone"));
        AddLight("IshidoroLight (Baked)", t, LightType.Point, new Vector3(0f, 1.85f, 0f), WarmLight, lightIntensity, lightRange, LightmapBakeType.Baked);
    }

    // ================================================================ TORII

    static void BuildTorii(Transform t)
    {
        foreach (float x in new[] { -2.3f, 2.3f })
        {
            Prim(PrimitiveType.Cylinder, "Pillar", t, new Vector3(x, 2.6f, 0f), new Vector3(0.5f, 2.6f, 0.5f), M("Vermilion"));
            Prim(PrimitiveType.Cylinder, "PillarBase", t, new Vector3(x, 0.3f, 0f), new Vector3(0.62f, 0.3f, 0.62f), M("Black"));
        }
        Prim(PrimitiveType.Cube, "Nuki (lower beam)", t, new Vector3(0f, 4.3f, 0f), new Vector3(6.2f, 0.3f, 0.3f), M("Vermilion"));
        Prim(PrimitiveType.Cube, "Gakuzuka (center post)", t, new Vector3(0f, 4.85f, 0f), new Vector3(0.3f, 0.8f, 0.3f), M("Vermilion"));
        Prim(PrimitiveType.Cube, "Kasagi (top beam)", t, new Vector3(0f, 5.35f, 0f), new Vector3(7.2f, 0.35f, 0.6f), M("Vermilion"));
        Prim(PrimitiveType.Cube, "Kasagi Top (black)", t, new Vector3(0f, 5.6f, 0f), new Vector3(7.6f, 0.2f, 0.7f), M("Black"));

        // Uplight from the ground
        AddLight("ToriiUplight (Spot, Baked)", t, LightType.Spot, new Vector3(0f, 0.2f, -3f), WarmLight, 15f, 10f,
            LightmapBakeType.Baked, new Vector3(-55f, 0f, 0f), 55f);
    }

    // ================================================================ SHRINE GROUNDS

    static void BuildShrineGrounds(Transform parent)
    {
        // Stone lanterns along the shrine path
        var toro = Group("Ishidoro (shrine path)", parent, Vector3.zero);
        foreach (float z in new[] { 38f, 46f })
            foreach (float x in new[] { -3.2f, 3.2f })
                BuildToro(toro, new Vector3(x, 0f, z), 1f, 3.5f, 6f);
        // A pair flanking the shrine steps
        BuildToro(toro, new Vector3(-3.4f, 0f, 53.6f), 1f, 3f, 5f);
        BuildToro(toro, new Vector3(3.4f, 0f, 53.6f), 1f, 3f, 5f);

        BuildShrine(Group("Shrine", parent, new Vector3(0f, 0f, 61f)));

        // Stacked mossy stone retaining walls on both sides of the shrine
        var walls = Group("RetainingWalls", parent, Vector3.zero);
        StoneWall(walls, -14f, -5.6f, 57.75f, 1.3f, 2.5f);
        StoneWall(walls, 5.6f, 14f, 57.75f, 1.3f, 2.5f);
    }

    static void BuildShrine(Transform sh)
    {
        // ---- Mossy stone base
        const float baseTop = 1.3f;
        Prim(PrimitiveType.Cube, "StoneBase", sh, new Vector3(0f, baseTop / 2f, 0f), new Vector3(11f, baseTop, 9f), M("MossyStone"));
        StoneWall(sh, -5.5f, -2.1f, -4.55f, baseTop);
        StoneWall(sh, 2.1f, 5.5f, -4.55f, baseTop);

        // ---- Steps
        for (int i = 0; i < 5; i++)
        {
            float top = (i + 1) * 0.26f;
            float zFront = -4.5f - (5 - i) * 0.45f;
            Prim(PrimitiveType.Cube, "Step" + i, sh, new Vector3(0f, top / 2f, zFront + 0.225f), new Vector3(4f, top, 0.45f), M(i < 3 ? "MossyStone" : "WoodLight"));
        }
        foreach (float x in new[] { -2.05f, 2.05f })
        {
            Prim(PrimitiveType.Cylinder, "StepRailPost", sh, new Vector3(x, 1.2f, -5.4f), new Vector3(0.14f, 0.45f, 0.14f), M("ShrineRed"));
            Prim(PrimitiveType.Sphere, "PostCap", sh, new Vector3(x, 1.7f, -5.4f), Vector3.one * 0.18f, M("ShrineRed"));
            Segment(sh, "StepRail", new Vector3(x, 1.55f, -5.4f), new Vector3(x, 2.0f, -4.4f), 0.08f, M("ShrineRed"), true);
        }

        // ---- Wooden floor with red railings
        Prim(PrimitiveType.Cube, "WoodFloor", sh, new Vector3(0f, baseTop + 0.025f, 0f), new Vector3(9.4f, 0.05f, 7.6f), M("WoodLight"), FullStatic, default, false);
        float rx = 4.5f, rzF = -3.6f, rzB = 3.6f, railY = baseTop;
        var postsX = new List<Vector3>();
        for (float x = -rx; x <= rx + 0.01f; x += 1.5f)
        {
            if (Mathf.Abs(x) > 1.6f) postsX.Add(new Vector3(x, 0f, rzF));
            postsX.Add(new Vector3(x, 0f, rzB));
        }
        for (float z = rzF + 1.2f; z < rzB - 0.1f; z += 1.2f)
        {
            postsX.Add(new Vector3(-rx, 0f, z));
            postsX.Add(new Vector3(rx, 0f, z));
        }
        foreach (var p in postsX)
        {
            Prim(PrimitiveType.Cylinder, "RailPost", sh, new Vector3(p.x, railY + 0.35f, p.z), new Vector3(0.14f, 0.35f, 0.14f), M("ShrineRed"));
            Prim(PrimitiveType.Sphere, "PostCap", sh, new Vector3(p.x, railY + 0.78f, p.z), Vector3.one * 0.17f, M("ShrineRed"), FullStatic, default, false);
        }
        foreach (float h in new[] { 0.35f, 0.62f })
        {
            Prim(PrimitiveType.Cube, "RailBack", sh, new Vector3(0f, railY + h, rzB), new Vector3(rx * 2f, 0.06f, 0.06f), M("ShrineRed"), FullStatic, default, false);
            Prim(PrimitiveType.Cube, "RailLeft", sh, new Vector3(-rx, railY + h, 0f), new Vector3(0.06f, 0.06f, rzB - rzF), M("ShrineRed"), FullStatic, default, false);
            Prim(PrimitiveType.Cube, "RailRight", sh, new Vector3(rx, railY + h, 0f), new Vector3(0.06f, 0.06f, rzB - rzF), M("ShrineRed"), FullStatic, default, false);
            Prim(PrimitiveType.Cube, "RailFrontL", sh, new Vector3(-3.05f, railY + h, rzF), new Vector3(2.9f, 0.06f, 0.06f), M("ShrineRed"), FullStatic, default, false);
            Prim(PrimitiveType.Cube, "RailFrontR", sh, new Vector3(3.05f, railY + h, rzF), new Vector3(2.9f, 0.06f, 0.06f), M("ShrineRed"), FullStatic, default, false);
        }

        // ---- Hall
        float hallY = baseTop + 1.4f;
        Prim(PrimitiveType.Cube, "HallWalls (plaster)", sh, new Vector3(0f, hallY, 0.6f), new Vector3(6f, 2.8f, 4.4f), M("Plaster"));
        foreach (float x in new[] { -3f, 3f })
            foreach (float z in new[] { -1.6f, 2.8f })
                Prim(PrimitiveType.Cylinder, "HallPillar", sh, new Vector3(x, hallY, z), new Vector3(0.26f, 1.4f, 0.26f), M("ShrineRed"));

        Prim(PrimitiveType.Cube, "DoorPanel (teal)", sh, new Vector3(0f, baseTop + 1.1f, -1.63f), new Vector3(2.6f, 1.8f, 0.05f), M("DarkTeal"));
        for (int i = 0; i <= 4; i++)
            Prim(PrimitiveType.Cube, "LatticeV", sh, new Vector3(-1.3f + i * 0.65f, baseTop + 1.1f, -1.68f), new Vector3(0.05f, 1.8f, 0.04f), M("ShrineRed"), FullStatic, default, false);
        for (int i = 0; i <= 3; i++)
            Prim(PrimitiveType.Cube, "LatticeH", sh, new Vector3(0f, baseTop + 0.2f + i * 0.6f, -1.68f), new Vector3(2.65f, 0.05f, 0.04f), M("ShrineRed"), FullStatic, default, false);

        // Front porch pillars and beams
        const float porchZ = -2.9f;
        foreach (float x in new[] { -3.2f, 3.2f })
            Prim(PrimitiveType.Cylinder, "PorchPillar", sh, new Vector3(x, 2.95f, porchZ), new Vector3(0.28f, 1.65f, 0.28f), M("ShrineRed"));
        Prim(PrimitiveType.Cube, "PorchBeamTop", sh, new Vector3(0f, 4.45f, porchZ), new Vector3(7f, 0.25f, 0.3f), M("ShrineRed"));
        Prim(PrimitiveType.Cube, "PorchBeamTie", sh, new Vector3(0f, 3.9f, porchZ), new Vector3(6.6f, 0.2f, 0.25f), M("ShrineRed"));
        foreach (float x in new[] { -3.2f, 3.2f })
            Prim(PrimitiveType.Cube, "PorchSideBeam", sh, new Vector3(x, 4.45f, (porchZ - 1.6f) / 2f), new Vector3(0.2f, 0.22f, 1.4f), M("ShrineRed"));

        // ---- Curved roof
        BuildCurvedRoof(sh, 6.9f, -0.2f, 7.4f);

        // ---- Front gable
        for (int i = 0; i < 5; i++)
        {
            float rowBottom = 4.6f + i * 0.46f, rowTop = rowBottom + 0.46f;
            float w = 2f * RoofHalfWidth(rowTop, 6.9f) - 0.15f;
            if (w < 0.25f) continue;
            Prim(PrimitiveType.Cube, "GablePlaster", sh, new Vector3(0f, rowBottom + 0.23f, -3.55f), new Vector3(w, 0.46f, 0.1f), M("Plaster"), FullStatic, default, false);
        }
        Prim(PrimitiveType.Cube, "CrestBoard", sh, new Vector3(0f, 5.55f, -3.66f), new Vector3(0.9f, 1.2f, 0.12f), M("ShrineRed"), FullStatic, default, false);
        Prim(PrimitiveType.Cylinder, "GoldCrest", sh, new Vector3(0f, 5.7f, -3.74f), new Vector3(0.55f, 0.03f, 0.55f), M("Gold"), FullStatic, new Vector3(90f, 0f, 0f), false);
        Prim(PrimitiveType.Cube, "Diamond", sh, new Vector3(0f, 6.3f, -3.64f), new Vector3(0.5f, 0.5f, 0.12f), M("ShrineRed"), FullStatic, new Vector3(0f, 0f, 45f), false);

        // ---- Shimenawa
        BuildShimenawa(sh, new Vector3(-3.2f, 4.2f, porchZ - 0.2f), new Vector3(3.2f, 4.2f, porchZ - 0.2f), 0.65f);

        // ---- Offering box and lights
        Prim(PrimitiveType.Cube, "OfferingBox", sh, new Vector3(0f, baseTop + 0.35f, -2.2f), new Vector3(1.4f, 0.7f, 0.7f), M("WoodDark"));
        AddLight("PorchLight (Baked)", sh, LightType.Point, new Vector3(0f, 3.9f, -2.3f), WarmWhiteLight, 2.5f, 6f, LightmapBakeType.Baked);
        foreach (float x in new[] { -3.9f, 3.9f })
        {
            HangingLantern(sh, new Vector3(x, 4.5f, -3.4f), M("LanternWhite"), 1.4f, "BigChochin");
            AddLight("ShrineLanternLight (Baked)", sh, LightType.Point, new Vector3(x, 3.6f, -3.9f), WarmWhiteLight, 3f, 7f, LightmapBakeType.Baked);
        }
    }

    static readonly float[] RoofLengths = { 1.8f, 1.6f, 1.5f };
    static readonly float[] RoofAngles = { 42f, 30f, 15f };

    // Roof underside half-width at height y
    static float RoofHalfWidth(float y, float ridgeY)
    {
        float x = 0f, top = ridgeY - 0.12f;
        for (int i = 0; i < 3; i++)
        {
            float a = RoofAngles[i] * Mathf.Deg2Rad;
            float drop = Mathf.Sin(a) * RoofLengths[i];
            if (y >= top - drop) return x + (top - y) / Mathf.Tan(a);
            x += Mathf.Cos(a) * RoofLengths[i];
            top -= drop;
        }
        return x;
    }

    static void BuildCurvedRoof(Transform sh, float ridgeY, float centerZ, float depth)
    {
        float[] lengths = RoofLengths;
        float[] angles = RoofAngles;
        foreach (int side in new[] { -1, 1 })
        {
            float x = 0f, y = ridgeY;
            for (int i = 0; i < 3; i++)
            {
                float a = angles[i] * Mathf.Deg2Rad;
                float dx = Mathf.Cos(a) * lengths[i] * side, dy = -Mathf.Sin(a) * lengths[i];
                var mid = new Vector3(x + dx / 2f, y + dy / 2f, centerZ);
                float zRot = side > 0 ? -angles[i] : angles[i];
                Prim(PrimitiveType.Cube, "RoofSegment", sh, mid, new Vector3(lengths[i] + 0.05f, 0.18f, depth), M("RoofCopper"), FullStatic, new Vector3(0f, 0f, zRot));
                // Red fascia board along the front edge, under the roof
                Prim(PrimitiveType.Cube, "RoofFascia", sh, mid + new Vector3(0f, -0.17f, -depth / 2f + 0.06f), new Vector3(lengths[i] + 0.05f, 0.22f, 0.12f), M("ShrineRed"), FullStatic, new Vector3(0f, 0f, zRot), false);
                x += dx;
                y += dy;
            }
        }
        Prim(PrimitiveType.Cube, "RoofRidge", sh, new Vector3(0f, ridgeY + 0.08f, centerZ), new Vector3(0.4f, 0.3f, depth + 0.2f), M("RoofCopper"));
    }

    static void BuildShimenawa(Transform parent, Vector3 a, Vector3 b, float sag)
    {
        var rope = Group("Shimenawa", parent, Vector3.zero);
        const int segments = 12;
        var pts = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            pts[i] = Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t);
        }
        for (int i = 0; i < segments; i++)
            Segment(rope, "RopePart", pts[i], pts[i + 1], 0.2f, M("Rope"));

        // Tassels hang at 5 points along the rope
        foreach (int i in new[] { 0, 3, 6, 9, 12 })
        {
            Prim(PrimitiveType.Sphere, "Knot", rope, pts[i] + Vector3.down * 0.1f, Vector3.one * 0.15f, M("Rope"), FullStatic, default, false);
            Prim(PrimitiveType.Cylinder, "Tassel", rope, pts[i] + Vector3.down * 0.32f, new Vector3(0.12f, 0.16f, 0.12f), M("Rope"), FullStatic, default, false);
        }

        foreach (int i in new[] { 2, 4, 8, 10 })
        {
            Vector3 top = pts[i] + Vector3.down * 0.12f;
            for (int k = 0; k < 4; k++)
            {
                float offX = k % 2 == 0 ? -0.04f : 0.04f;
                Prim(PrimitiveType.Cube, "Shide", rope, top + new Vector3(offX, -0.08f - k * 0.13f, -0.02f), new Vector3(0.1f, 0.13f, 0.01f), M("Paper"), FullStatic, default, false);
            }
        }
    }

    // A wall of stacked stone blocks of random sizes along X
    static void StoneWall(Transform parent, float xStart, float xEnd, float z, float height, float depth = 0.5f)
    {
        var wall = Group("StoneWall", parent, Vector3.zero);
        int rows = Mathf.Max(2, Mathf.RoundToInt(height / 0.45f));
        float rowH = height / rows;
        for (int r = 0; r < rows; r++)
        {
            float x = xStart + (r % 2 == 0 ? 0f : -0.3f);
            while (x < xEnd)
            {
                float w = Rand(0.6f, 1.2f);
                float x0 = Mathf.Max(x, xStart), x1 = Mathf.Min(x + w, xEnd);
                if (x1 - x0 > 0.15f)
                {
                    float hJit = rowH * Rand(0.88f, 1f);
                    Prim(PrimitiveType.Cube, "Block", wall, new Vector3((x0 + x1) / 2f, r * rowH + hJit / 2f, z + Rand(-0.04f, 0.04f)),
                        new Vector3((x1 - x0) - 0.05f, hJit, depth), M(RandInt(3) == 0 ? "Stone" : "MossyStone"));
                }
                x += w;
            }
        }
        Prim(PrimitiveType.Cube, "MossTop", wall, new Vector3((xStart + xEnd) / 2f, height + 0.03f, z), new Vector3(xEnd - xStart, 0.08f, depth + 0.05f), M("Moss"), FullStatic, default, false);
    }

    // ================================================================ POND

    static void BuildPond(Transform pond)
    {
        var water = Group("Water (circles and ovals)", pond, Vector3.zero);
        var shapes = new[]
        {
            new Vector4(0f, 0f, 9.5f, 6.5f),
            new Vector4(2.8f, 1.6f, 5f, 5f),
            new Vector4(-2.8f, -1.2f, 5.5f, 3.8f),
            new Vector4(-1f, 2.4f, 3.5f, 3.5f),
        };
        for (int i = 0; i < shapes.Length; i++)
        {
            var s = shapes[i];
            Prim(PrimitiveType.Cylinder, "WaterShape", water, new Vector3(s.x, 0.03f + i * 0.002f, s.y), new Vector3(s.z, 0.01f, s.w), M("Water"), FullStatic, default, false);
        }

        // Earth banks raised around the water
        var banks = Group("Banks", pond, Vector3.zero);
        for (int i = 0; i < 20; i++)
        {
            float a = i / 20f * Mathf.PI * 2f;
            bool south = Mathf.Sin(a) < -0.5f;
            var p = new Vector3(Mathf.Cos(a) * 7.1f, -0.05f, Mathf.Sin(a) * 5.3f);
            float s = Rand(2.2f, 3f);
            Nature(Prim(PrimitiveType.Sphere, "Bank", banks, p, new Vector3(s, south ? 0.5f : Rand(0.9f, 1.3f), s), M("Earth"), FullStatic, default, false));
        }

        var rocks = Group("RockBorder", pond, Vector3.zero);
        for (int i = 0; i < 26; i++)
        {
            float a = i / 26f * Mathf.PI * 2f + Rand(-0.05f, 0.05f);
            bool south = Mathf.Sin(a) < -0.5f;
            var p = new Vector3(Mathf.Cos(a) * 5.6f, 0.1f, Mathf.Sin(a) * 4.2f);
            float s = south ? Rand(0.5f, 0.7f) : Rand(0.8f, 1.5f);
            float h = south ? 0.45f : Rand(0.6f, 0.95f);
            Prim(PrimitiveType.Sphere, "Rock", rocks, p, new Vector3(s, s * h, s), M(RandInt(2) == 0 ? "Rock" : "MossyStone"), FullStatic, new Vector3(0f, Rand(0f, 360f), 0f));
        }

        // Rock island with a small stone lantern
        var island = Group("Island", pond, new Vector3(-0.4f, 0f, 0.2f));
        Prim(PrimitiveType.Sphere, "IslandRock", island, Vector3.zero, new Vector3(2f, 0.7f, 1.6f), M("Rock"));
        Prim(PrimitiveType.Sphere, "IslandMoss", island, new Vector3(0f, 0.2f, 0f), new Vector3(1.6f, 0.35f, 1.2f), M("Moss"), FullStatic, default, false);
        BuildToro(island, new Vector3(0f, 0.28f, 0f), 0.5f, 1.5f, 3f);

        var falls = Group("Waterfall", pond, Vector3.zero);
        var pile = new[]
        {
            new Vector4(4.6f, 0.4f, 2.6f, 1.9f), new Vector4(5.5f, 0.45f, 1.5f, 1.7f), new Vector4(3.8f, 0.4f, 3.4f, 1.6f),
            new Vector4(4.9f, 1.2f, 2.4f, 1.5f), new Vector4(5.4f, 1.1f, 3.2f, 1.3f), new Vector4(5.1f, 1.9f, 2.9f, 1.2f),
            new Vector4(5.6f, 2.5f, 3.3f, 0.9f),
        };
        foreach (var r in pile)
            Prim(PrimitiveType.Sphere, "PileRock", falls, new Vector3(r.x, r.y, r.z), new Vector3(r.w, r.w * 0.75f, r.w), M(RandInt(2) == 0 ? "Rock" : "MossyStone"), FullStatic, new Vector3(0f, Rand(0f, 360f), 0f));
        BuildWaterfallFX(falls, new Vector3(4.5f, 2.2f, 2.3f), new Vector3(3.7f, 0.1f, 1.7f));

        // Ferns around the banks
        for (int i = 0; i < 10; i++)
        {
            float a = Rand(0f, Mathf.PI * 2f);
            if (Mathf.Sin(a) < -0.5f) continue;
            Fern(pond, new Vector3(Mathf.Cos(a) * 6.4f, 0.3f, Mathf.Sin(a) * 4.9f), Rand(0.8f, 1.2f));
        }

        // Real-time reflection probe
        var probeGo = new GameObject("PondReflectionProbe (Realtime)");
        probeGo.transform.SetParent(pond, false);
        probeGo.transform.localPosition = new Vector3(0f, 1f, 0f);
        var rp = probeGo.AddComponent<ReflectionProbe>();
        rp.mode = ReflectionProbeMode.Realtime;
        rp.refreshMode = ReflectionProbeRefreshMode.EveryFrame;
        rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        rp.resolution = 128;
        rp.size = new Vector3(13f, 6f, 10f);
        rp.importance = 2;
        rp.hdr = true;
    }

    static void BuildWaterfallFX(Transform parent, Vector3 top, Vector3 bottom)
    {
        var fall = NewPS("FallingWater", parent, M("P_Water"));
        fall.transform.localPosition = top;
        Vector3 toCenter = new Vector3(-top.x, 0f, -top.z).normalized;
        fall.transform.localRotation = Quaternion.LookRotation(toCenter, Vector3.up);
        {
            var m = fall.main;
            m.loop = true;
            m.playOnAwake = true;
            m.prewarm = true;
            m.duration = 2f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 0.9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 0.9f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
            m.gravityModifier = 1f;
            m.maxParticles = 300;

            var e = fall.emission;
            e.enabled = true;
            e.rateOverTime = 140f;

            var sh = fall.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 4f;
            sh.radius = 0.25f;

            var col = fall.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white, new Vector2(0f, 0.8f), new Vector2(1f, 0.2f)));

            var r = fall.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.08f;
            r.lengthScale = 2f;
        }

        // Soft mist where the water hits the pond
        var mist = NewPS("SplashMist", parent, M("P_Smoke"));
        mist.transform.localPosition = bottom;
        {
            var m = mist.main;
            m.loop = true;
            m.playOnAwake = true;
            m.prewarm = true;
            m.duration = 2f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1f, 1.6f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startColor = new Color(0.85f, 0.9f, 1f, 1f);
            m.maxParticles = 40;

            var e = mist.emission;
            e.enabled = true;
            e.rateOverTime = 15f;

            var sh = mist.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.3f;

            var col = mist.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white, new Vector2(0f, 0f), new Vector2(0.2f, 0.2f), new Vector2(1f, 0f)));
        }
    }

    // ================================================================ FOREST + PLANTS

    // Areas kept free of trees
    static bool IsClearArea(float x, float z, float margin)
    {
        float ax = Mathf.Abs(x);
        if (ax < 9f + margin && z > -6f && z < 34f) return true;
        if (ax < 15f + margin && z > 32f && z < 67f) return true;
        float dx = x - PondCenter.x, dz = z - PondCenter.z;
        if (dx * dx / 100f + dz * dz / 64f < 1.4f) return true;
        if (ax < 6f && z > -16f && z <= -6f) return true;
        return false;
    }

    static void BuildForest(Transform forest)
    {
        // ---- Tall cedars all around
        var trees = Group("Trees", forest, Vector3.zero);
        int placed = 0;
        for (int tries = 0; tries < 4000 && placed < 110; tries++)
        {
            float x = Rand(-45f, 45f), z = Rand(-25f, 80f);
            if (IsClearArea(x, z, 1.5f)) continue;
            bool behindShrine = z > 64f && Mathf.Abs(x) < 22f;
            if (behindShrine) BroadTree(trees, new Vector3(x, 0f, z), Rand(0.8f, 1.1f));
            else Cedar(trees, new Vector3(x, 0f, z), Rand(10f, 18f));
            placed++;
        }

        // ---- Bushes
        var bushes = Group("Bushes", forest, Vector3.zero);
        for (int i = 0; i < 18; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            Bush(bushes, new Vector3(side * Rand(6.3f, 8.2f), 0.15f, Rand(-3f, 31f)), Rand(1f, 1.8f));
        }
        for (int i = 0; i < 14; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            float z = Rand(34f, 51f);
            if (Mathf.Abs(z - 38f) < 1.2f || Mathf.Abs(z - 46f) < 1.2f) z += 2.4f;
            float x = side * Rand(4.2f, 5.2f);
            if (side > 0f && z > 39f && z < 53f) continue;
            Bush(bushes, new Vector3(x, 0.15f, z), Rand(0.8f, 1.3f));
        }
        for (int i = 0; i < 14; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            Bush(bushes, new Vector3(side * Rand(6f, 13.5f), 1.45f, Rand(57.2f, 58.5f)), Rand(1f, 1.6f));
            Bush(bushes, new Vector3(side * Rand(6f, 13.5f), 0.1f, Rand(55.4f, 55.9f)), Rand(0.6f, 1f));
        }
        int edgeBushes = 0;
        for (int tries = 0; tries < 2000 && edgeBushes < 40; tries++)
        {
            float x = Rand(-30f, 30f), z = Rand(-12f, 72f);
            if (IsClearArea(x, z, 0f) || !IsClearArea(x, z, 4f)) continue;
            Bush(bushes, new Vector3(x, 0.1f, z), Rand(1f, 2.2f));
            edgeBushes++;
        }

        // ---- Ferns near paths and rocks
        var ferns = Group("Ferns", forest, Vector3.zero);
        for (int i = 0; i < 30; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            float z = Rand(-2f, 56f);
            float x = side * (z < 33f ? Rand(5.8f, 8f) : Rand(3.9f, 6f));
            if (side > 0f && z > 38f && z < 54f) x = side * Rand(3.9f, 4.4f);
            Fern(ferns, new Vector3(x, 0.05f, z), Rand(0.8f, 1.3f));
        }

        // ---- Mossy boulders of mixed sizes
        var boulders = Group("Boulders", forest, Vector3.zero);
        int b = 0;
        for (int tries = 0; tries < 2000 && b < 45; tries++)
        {
            float x = Rand(-35f, 35f), z = Rand(-15f, 75f);
            if (IsClearArea(x, z, 0.5f)) continue;
            Boulder(boulders, new Vector3(x, 0f, z), Rand(0.5f, 2.6f));
            b++;
        }
        // A few smaller ones close to the paths
        for (int i = 0; i < 10; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            Boulder(boulders, new Vector3(side * Rand(5.5f, 7f), 0f, Rand(33f, 52f)), Rand(0.4f, 0.9f));
        }
    }

    static void Cedar(Transform parent, Vector3 pos, float h)
    {
        var t = Group("Cedar", parent, pos, new Vector3(0f, Rand(0f, 360f), 0f));
        float r = Rand(0.35f, 0.55f);
        Nature(Prim(PrimitiveType.Cylinder, "Trunk", t, new Vector3(0f, h / 2f, 0f), new Vector3(r * 2f, h / 2f, r * 2f), M("Trunk")));
        Nature(Prim(PrimitiveType.Sphere, "FoliageLow", t, new Vector3(0f, h * 0.55f, 0f), new Vector3(4.2f, h * 0.38f, 4.2f), M("CedarLeaves"), FullStatic, default, false));
        Nature(Prim(PrimitiveType.Sphere, "FoliageMid", t, new Vector3(0.2f, h * 0.76f, 0.1f), new Vector3(3.3f, h * 0.3f, 3.3f), M("CedarLeaves"), FullStatic, default, false));
        Nature(Prim(PrimitiveType.Sphere, "FoliageTop", t, new Vector3(0f, h * 0.93f, 0f), new Vector3(2f, h * 0.2f, 2f), M("CedarLeaves"), FullStatic, default, false));
    }

    static void BroadTree(Transform parent, Vector3 pos, float s)
    {
        var t = Group("RoundTree", parent, pos, new Vector3(0f, Rand(0f, 360f), 0f));
        Nature(Prim(PrimitiveType.Cylinder, "Trunk", t, new Vector3(0f, 2f * s, 0f), new Vector3(0.4f, 2f * s, 0.4f), M("Trunk")));
        Nature(Prim(PrimitiveType.Sphere, "LeavesLow", t, new Vector3(0f, 4.6f * s, 0f), Vector3.one * 4.2f * s, M("Leaves"), FullStatic, default, false));
        Nature(Prim(PrimitiveType.Sphere, "LeavesTop", t, new Vector3(0.4f, 6.3f * s, 0.3f), Vector3.one * 2.8f * s, M("Leaves"), FullStatic, default, false));
    }

    static void Bush(Transform parent, Vector3 pos, float s)
    {
        var t = Group("Bush", parent, pos);
        string m = RandInt(2) == 0 ? "BushA" : "BushB";
        Nature(Prim(PrimitiveType.Sphere, "Clump", t, Vector3.zero, new Vector3(s, s * 0.65f, s * Rand(0.8f, 1.1f)), M(m), FullStatic, default, false));
        Nature(Prim(PrimitiveType.Sphere, "Clump2", t, new Vector3(s * 0.35f, -0.05f, s * 0.2f), new Vector3(s * 0.7f, s * 0.5f, s * 0.7f), M(m), FullStatic, default, false));
    }

    static void Fern(Transform parent, Vector3 pos, float s)
    {
        var t = Group("Fern", parent, pos, new Vector3(0f, Rand(0f, 360f), 0f));
        for (int i = 0; i < 6; i++)
        {
            var leaf = Group("Frond", t, Vector3.zero, new Vector3(0f, i * 60f + Rand(-10f, 10f), 0f));
            Nature(Prim(PrimitiveType.Sphere, "Leaf", leaf, new Vector3(0f, 0.15f * s, 0.3f * s), new Vector3(0.14f, 0.03f, 0.7f) * s, M("Fern"), FullStatic, new Vector3(-25f, 0f, 0f), false));
        }
    }

    static void Boulder(Transform parent, Vector3 pos, float s)
    {
        var t = Group("Boulder", parent, pos, new Vector3(0f, Rand(0f, 360f), 0f));
        Nature(Prim(PrimitiveType.Sphere, "Rock", t, new Vector3(0f, s * 0.2f, 0f), new Vector3(s * Rand(0.9f, 1.3f), s * 0.7f, s), M(RandInt(3) == 0 ? "Rock" : "MossyStone"), FullStatic, default, s > 1f));
        if (RandInt(10) < 6)
            Nature(Prim(PrimitiveType.Sphere, "MossCap", t, new Vector3(0f, s * 0.42f, 0f), new Vector3(s * 0.75f, s * 0.3f, s * 0.7f), M("Moss"), FullStatic, default, false));
    }

    // ================================================================ PEOPLE

    // Stylized person
    static Transform Person(Transform parent, string name, Vector3 localPos, float yaw, bool silhouette, int look,
        float scale = 1f, int lantern = 0, bool lanternLight = false, bool keeper = false)
    {
        var root = Group(name, parent, localPos, new Vector3(0f, yaw, 0f));
        root.localScale = Vector3.one * scale;
        var body = Group("Body", root, Vector3.zero);

        Material cloth = silhouette ? M("Silhouette") : keeper ? M("Happi") : M(YukataNames[look % YukataNames.Length]);
        Material obi = silhouette ? M("Silhouette") : M(ObiNames[look % ObiNames.Length]);
        Material skin = silhouette ? M("Silhouette") : M("Skin");
        Material hair = silhouette ? M("Silhouette") : M("Hair");

        Prim(PrimitiveType.Capsule, "Yukata", body, new Vector3(0f, 0.78f, 0f), new Vector3(0.46f, 0.78f, 0.34f), cloth, Dynamic, default, false);
        Prim(PrimitiveType.Cylinder, "Obi", body, new Vector3(0f, 0.98f, 0f), new Vector3(0.48f, 0.07f, 0.36f), obi, Dynamic, default, false);
        Prim(PrimitiveType.Capsule, "SleeveL", body, new Vector3(-0.27f, 1.12f, 0.03f), new Vector3(0.14f, 0.3f, 0.14f), cloth, Dynamic, new Vector3(0f, 0f, -8f), false);
        Prim(PrimitiveType.Capsule, "SleeveR", body, new Vector3(0.27f, 1.12f, 0.03f), new Vector3(0.14f, 0.3f, 0.14f), cloth, Dynamic, new Vector3(0f, 0f, 8f), false);
        Prim(PrimitiveType.Sphere, "Head", body, new Vector3(0f, 1.72f, 0f), new Vector3(0.24f, 0.27f, 0.25f), skin, Dynamic, default, false);
        Prim(PrimitiveType.Sphere, "Hair", body, new Vector3(0f, 1.77f, -0.035f), new Vector3(0.26f, 0.25f, 0.25f), hair, Dynamic, default, false);
        if (keeper && !silhouette)
            Prim(PrimitiveType.Cylinder, "Hachimaki", body, new Vector3(0f, 1.79f, 0f), new Vector3(0.27f, 0.025f, 0.27f), M("ClothWhite"), Dynamic, default, false);

        if (lantern > 0)
        {
            // A small paper lantern hanging from a stick held in the right hand
            Segment(body, "LanternStick", new Vector3(0.3f, 0.98f, 0.12f), new Vector3(0.32f, 1.05f, 0.42f), 0.015f, M("WoodLight"), false, Dynamic);
            Prim(PrimitiveType.Sphere, "HandLantern", body, new Vector3(0.32f, 0.88f, 0.42f), new Vector3(0.18f, 0.22f, 0.18f), M(lantern == 1 ? "LanternRed" : "LanternWhite"), Dynamic, default, false);
            if (lanternLight)
                AddLight("HandLanternLight (Realtime)", body, LightType.Point, new Vector3(0.32f, 0.88f, 0.42f), WarmLight, 0.9f, 3f, LightmapBakeType.Realtime);
        }

        if (!silhouette)
        {
            // Gentle idle sway
            var sway = root.gameObject.AddComponent<LanternSway>();
            sway.angle = 1.2f;
            sway.speed = 0.5f;
        }
        return root;
    }

    static void BuildPeople(Transform people)
    {
        // ---- Customers at the stalls
        var customers = Group("StallCustomers", people, Vector3.zero);
        int look = 0;
        for (int i = 0; i < 4; i++)
        {
            float z = StallZ[i];
            Person(customers, "Customer", new Vector3(-2.95f, 0f, z + Rand(-0.6f, 0.6f)), -90f + Rand(-15f, 15f), false, look++, 1f, i % 2 == 0 ? 1 : 0);
            Person(customers, "Customer", new Vector3(2.95f, 0f, z + Rand(-0.6f, 0.6f)), 90f + Rand(-15f, 15f), false, look++, 1f, i % 2 == 1 ? 2 : 0);
        }
        // A few kids next to their parents
        Person(customers, "Kid", new Vector3(-2.9f, 0f, 3.9f), -80f, false, 4, 0.65f, 1);
        Person(customers, "Kid", new Vector3(2.9f, 0f, 9.9f), 95f, false, 1, 0.65f);
        Person(customers, "Kid", new Vector3(2.9f, 0f, 21.8f), 85f, false, 5, 0.65f, 2);

        // ---- Visitors walking up and down the street
        var walkers = Group("Walkers", people, Vector3.zero);
        var lanes = new[]
        {
            new Vector4(-1.0f, 1f, 29f, 0.7f), new Vector4(0.9f, 28f, 2f, 0.8f),
            new Vector4(-0.3f, 6f, 30f, 0.6f), new Vector4(1.6f, 2f, 24f, 0.9f), new Vector4(0.6f, 34f, 50f, 0.7f),
        };
        for (int i = 0; i < lanes.Length; i++)
        {
            var l = lanes[i];
            var a = new Vector3(l.x, 0f, l.y);
            var b = new Vector3(l.x, 0f, l.z);
            var p = Person(walkers, "Walker", a, b.z > a.z ? 0f : 180f, false, look++, 1f, i < 2 ? 1 + i : 0, i < 2);
            Object.DestroyImmediate(p.GetComponent<LanternSway>());
            var w = p.gameObject.AddComponent<FestivalWalker>();
            w.pointA = a;
            w.pointB = b;
            w.speed = l.w;
            w.body = p.Find("Body");
        }

        // ---- Visitors at the shrine
        var shrine = Group("ShrineVisitors", people, Vector3.zero);
        Person(shrine, "Visitor", new Vector3(-1.1f, 0f, 52.8f), 0f, false, look++);
        Person(shrine, "Visitor", new Vector3(1.2f, 0f, 53.2f), -10f, false, look++, 1f, 2);
        Person(shrine, "Visitor (praying)", new Vector3(0.3f, 1.35f, 58f), 0f, false, look++);
        Person(shrine, "Visitor", new Vector3(-0.4f, 1.35f, 58.1f), 5f, false, look++);

        // ---- A group by the pond watching the fireworks
        var pondGroup = Group("PondWatchers", people, Vector3.zero);
        var fireworks = new Vector3(0f, 30f, 95f);
        for (int i = 0; i < 5; i++)
        {
            var pos = new Vector3(PondCenter.x - 3f + i * 1.4f, 0f, PondCenter.z - 5.9f + Rand(-0.3f, 0.3f));
            Vector3 dir = fireworks - pos;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            Person(pondGroup, "Watcher", pos, yaw, false, look++, i == 2 ? 0.65f : 1f, i == 1 ? 1 : i == 3 ? 2 : 0);
        }

        // ---- Far-away silhouettes
        var far = Group("Silhouettes (distant)", people, Vector3.zero);
        var farSpots = new[]
        {
            new Vector3(-1.5f, 0f, -9f), new Vector3(0.8f, 0f, -11f), new Vector3(2f, 0f, -8.5f),
            new Vector3(-7f, 0f, 6.2f), new Vector3(7.2f, 0f, 12.1f), new Vector3(-7.3f, 0f, 18f), new Vector3(7f, 0f, 24.2f),
            new Vector3(PondCenter.x - 1f, 0f, PondCenter.z + 6.6f), new Vector3(PondCenter.x + 1.5f, 0f, PondCenter.z + 6.9f),
            new Vector3(-8f, 0f, 54.5f), new Vector3(9.5f, 0f, 54.8f),
        };
        foreach (var p in farSpots)
            Person(far, "Silhouette", p, Rand(0f, 360f), true, 0, Rand(0.9f, 1.05f));
    }

    // ================================================================ PROBES

    static void BuildProbes(Transform parent)
    {
        // Light Probe Group
        var lpGo = new GameObject("LightProbeGroup");
        lpGo.transform.SetParent(parent, false);
        var lpg = lpGo.AddComponent<LightProbeGroup>();
        var pts = new List<Vector3>();
        foreach (float y in new[] { 0.6f, 2.2f, 4f })
            for (float x = -6f; x <= 6.01f; x += 3f)
                for (float z = -2f; z <= 66.01f; z += 4f)
                {
                    bool insideShrineBase = Mathf.Abs(x) < 5.6f && z > 56.4f && z < 65.6f && y < 1.4f;
                    if (!insideShrineBase) pts.Add(new Vector3(x, y, z));
                }
        foreach (float y in new[] { 0.6f, 2.4f })
            for (float x = PondCenter.x - 6f; x <= PondCenter.x + 6.01f; x += 4f)
                for (float z = PondCenter.z - 6f; z <= PondCenter.z + 6.01f; z += 4f)
                    pts.Add(new Vector3(x, y, z));
        // Sparse probes at the forest edge
        foreach (float x in new[] { -10f, 10f })
            for (float z = -2f; z <= 62.01f; z += 8f)
                pts.Add(new Vector3(x, 2f, z));
        lpg.probePositions = pts.ToArray();

        // Baked reflection probes
        AddBakedReflectionProbe(parent, "StreetReflectionProbe (Baked)", new Vector3(0f, 2f, 15f), new Vector3(16f, 9f, 36f));
        AddBakedReflectionProbe(parent, "ShrineReflectionProbe (Baked)", new Vector3(0f, 3f, 50f), new Vector3(28f, 12f, 32f));
    }

    static void AddBakedReflectionProbe(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var rp = go.AddComponent<ReflectionProbe>();
        rp.mode = ReflectionProbeMode.Baked;
        rp.size = size;
        rp.resolution = 256;
        rp.boxProjection = true;
        rp.hdr = true;
        rp.importance = 1;
    }

    // ================================================================ PARTICLE HELPERS

    static ParticleSystem NewPS(string name, Transform parent, Material mat, Material trailMat = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        if (trailMat != null) r.trailMaterial = trailMat;

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        return ps;
    }

    static void SetBurst(ParticleSystem ps, int count)
    {
        var e = ps.emission;
        e.enabled = true;
        e.rateOverTime = 0f;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
    }

    // Gradient from (time, alpha) keys
    static Gradient Fade(Color start, Color end, params Vector2[] alphaKeys)
    {
        var g = new Gradient();
        var a = new GradientAlphaKey[alphaKeys.Length];
        for (int i = 0; i < alphaKeys.Length; i++) a[i] = new GradientAlphaKey(alphaKeys[i].y, alphaKeys[i].x);
        g.SetKeys(new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) }, a);
        return g;
    }

    static ParticleSystem.MinMaxCurve Shrink(float from, float to) =>
        new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));

    // ================================================================ FIREWORKS

    enum FireworkType { Peony, Willow, Crackle }

    static void BuildFireworks(Transform parent)
    {
        Light fireworkLight = MakeFireworkLightPrefab();

        var templatesRoot = Group("Templates (disabled, copied at runtime)", parent, new Vector3(0f, 0f, 95f));
        var templates = new List<GameObject>
        {
            BuildFirework(templatesRoot, "FW_Peony_Red", new Color(1f, 0.25f, 0.35f), new Color(1f, 0.5f, 0.7f), FireworkType.Peony, fireworkLight),
            BuildFirework(templatesRoot, "FW_Peony_Blue", new Color(0.3f, 0.6f, 1f), new Color(0.5f, 0.9f, 1f), FireworkType.Peony, fireworkLight),
            BuildFirework(templatesRoot, "FW_Peony_Green", new Color(0.4f, 1f, 0.4f), new Color(1f, 0.95f, 0.4f), FireworkType.Peony, fireworkLight),
            BuildFirework(templatesRoot, "FW_Willow_Gold", new Color(1f, 0.75f, 0.3f), new Color(1f, 0.6f, 0.15f), FireworkType.Willow, fireworkLight),
            BuildFirework(templatesRoot, "FW_Crackle_Silver", new Color(1f, 0.95f, 0.8f), new Color(0.9f, 0.9f, 1f), FireworkType.Crackle, fireworkLight),
        };
        foreach (var t in templates) t.SetActive(false);

        // Trigger box in the torii gate
        var showGo = new GameObject("FireworkShow (Trigger at Torii)");
        showGo.transform.SetParent(parent, false);
        showGo.transform.localPosition = new Vector3(0f, 2f, 33f);
        var box = showGo.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(5f, 4f, 2f);
        var show = showGo.AddComponent<FireworkShow>();
        show.fireworkTemplates = templates.ToArray();
        show.launchAreaCenter = new Vector3(0f, 0f, 95f);
        show.launchAreaSize = new Vector3(60f, 0f, 16f);
    }

    static Light MakeFireworkLightPrefab()
    {
        // The Lights module copies this light onto a few burst particles
        var go = new GameObject("FireworkLight");
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 100f;
        l.intensity = 250f;
        l.shadows = LightShadows.None;
        l.lightmapBakeType = LightmapBakeType.Realtime;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/FireworkLight.prefab");
        Object.DestroyImmediate(go);
        return prefab.GetComponent<Light>();
    }

    static GameObject BuildFirework(Transform parent, string name, Color colorA, Color colorB, FireworkType type, Light lightPrefab)
    {
        // ---------- Rocket
        var rocket = NewPS(name, parent, M("P_Spark"), M("P_Trail"));
        {
            var m = rocket.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.35f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(25f, 28f);
            m.startSize = 0.35f;
            m.startColor = new Color(1f, 0.85f, 0.6f);
            m.gravityModifier = 0.3f;
            m.maxParticles = 4;
            SetBurst(rocket, 1);

            var sh = rocket.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 3f;
            sh.radius = 0.1f;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var tr = rocket.trails;
            tr.enabled = true;
            tr.ratio = 1f;
            tr.lifetime = 0.5f;
            tr.minVertexDistance = 0.3f;
            tr.dieWithParticles = false;
            tr.widthOverTrail = Shrink(1f, 0f);
            tr.colorOverTrail = Fade(Color.white, Color.white, new Vector2(0f, 1f), new Vector2(1f, 0f));
        }

        // ---------- Burst
        int count; float spdMin, spdMax, lifeMin, lifeMax, gravity, trailLife, size, drag;
        switch (type)
        {
            case FireworkType.Willow:
                count = 140; spdMin = 14f; spdMax = 16f; lifeMin = 3.6f; lifeMax = 4.4f;
                gravity = 0.55f; trailLife = 1.4f; size = 0.45f; drag = 1.6f; break;
            case FireworkType.Crackle:
                count = 160; spdMin = 18f; spdMax = 21f; lifeMin = 1.4f; lifeMax = 1.8f;
                gravity = 0.3f; trailLife = 0.25f; size = 0.5f; drag = 1.5f; break;
            default:
                count = 220; spdMin = 20f; spdMax = 23f; lifeMin = 1.8f; lifeMax = 2.3f;
                gravity = 0.35f; trailLife = 0.35f; size = 0.6f; drag = 1.5f; break;
        }

        var burst = NewPS("Burst", rocket.transform, M("P_Spark"), M("P_Trail"));
        {
            var m = burst.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            m.startSpeed = new ParticleSystem.MinMaxCurve(spdMin, spdMax);
            m.startSize = size;
            m.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            m.gravityModifier = gravity;
            m.maxParticles = count + 20;
            SetBurst(burst, count);

            var sh = burst.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.2f;
            sh.radiusThickness = 0f;

            var lv = burst.limitVelocityOverLifetime;
            lv.enabled = true;
            lv.limit = 200f;
            lv.drag = drag;

            var col = burst.colorOverLifetime;
            col.enabled = true;
            col.color = type == FireworkType.Willow
                ? new ParticleSystem.MinMaxGradient(Fade(Color.white, new Color(1f, 0.55f, 0.2f), new Vector2(0f, 1f), new Vector2(0.7f, 0.9f), new Vector2(1f, 0f)))
                : new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white, new Vector2(0f, 1f), new Vector2(0.75f, 1f), new Vector2(1f, 0f)));

            var sol = burst.sizeOverLifetime;
            sol.enabled = true;
            sol.size = Shrink(1f, 0.3f);

            var tr = burst.trails;
            tr.enabled = true;
            tr.ratio = 1f;
            tr.lifetime = trailLife;
            tr.minVertexDistance = 0.4f;
            tr.dieWithParticles = true;
            tr.inheritParticleColor = true;
            tr.widthOverTrail = Shrink(1f, 0f);
            tr.colorOverTrail = Fade(Color.white, Color.white, new Vector2(0f, 1f), new Vector2(1f, 0f));

            // A few sparks carry a real-time light
            var lights = burst.lights;
            lights.enabled = true;
            lights.light = lightPrefab;
            lights.ratio = 4f / count;
            lights.useRandomDistribution = true;
            lights.useParticleColor = true;
            lights.alphaAffectsIntensity = true;
            lights.sizeAffectsRange = false;
            lights.maxLights = 3;

            var sub = rocket.subEmitters;
            sub.enabled = true;
            sub.AddSubEmitter(burst, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritNothing, 1f);
        }

        // ---------- Crackle (crackle type only)
        if (type == FireworkType.Crackle)
        {
            var crackle = NewPS("Crackle", burst.transform, M("P_Spark"));
            var m = crackle.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
            m.startColor = new Color(1f, 1f, 0.85f);
            m.gravityModifier = 0.2f;
            m.maxParticles = 1000;
            SetBurst(crackle, 5);

            var sh = crackle.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.05f;

            var col = crackle.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white,
                new Vector2(0f, 1f), new Vector2(0.3f, 0.2f), new Vector2(0.5f, 1f), new Vector2(0.8f, 0.2f), new Vector2(1f, 0f)));

            var sub = burst.subEmitters;
            sub.enabled = true;
            sub.AddSubEmitter(crackle, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritNothing, 0.6f);
        }

        // ---------- Lingering smoke (sub emitter on rocket death)
        var smoke = NewPS("Smoke", rocket.transform, M("P_Smoke"));
        {
            var m = smoke.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(9f, 13f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(8f, 14f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startColor = new Color(0.55f, 0.57f, 0.62f, 1f);
            m.gravityModifier = -0.01f;
            m.maxParticles = 30;
            SetBurst(smoke, 8);

            var sh = smoke.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 6f;

            var col = smoke.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white,
                new Vector2(0f, 0f), new Vector2(0.08f, 0.35f), new Vector2(1f, 0f)));

            var sol = smoke.sizeOverLifetime;
            sol.enabled = true;
            sol.size = Shrink(0.6f, 1.4f);

            var sub = rocket.subEmitters;
            sub.AddSubEmitter(smoke, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritNothing, 1f);
        }

        return rocket.gameObject;
    }

    // ================================================================ AMBIENT FX (stars, fireflies)

    static void BuildAmbientFX(Transform parent)
    {
        var stars = NewPS("Stars", parent, M("P_Glow"));
        {
            stars.transform.localPosition = new Vector3(0f, 0f, 30f);
            var m = stars.main;
            m.loop = true;
            m.playOnAwake = true;
            m.duration = 10f;
            m.startLifetime = 100000f;
            m.startSpeed = 0f;
            m.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.85f, 1f), Color.white);
            m.maxParticles = 150;
            SetBurst(stars, 150);

            var sh = stars.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 200f;
            sh.radiusThickness = 0f;
        }

        // Fireflies over the pond
        Fireflies(parent, "Fireflies (pond)", PondCenter + new Vector3(0f, 1.2f, 0f), new Vector3(10f, 1.5f, 8f), 5f, 40);

        // A few fireflies deep in the forest on both sides
        Fireflies(parent, "Fireflies (forest left)", new Vector3(-22f, 1.8f, 25f), new Vector3(16f, 3f, 50f), 1.2f, 12);
        Fireflies(parent, "Fireflies (forest right)", new Vector3(24f, 1.8f, 25f), new Vector3(16f, 3f, 50f), 1.2f, 12);
    }

    static void Fireflies(Transform parent, string name, Vector3 pos, Vector3 boxSize, float rate, int max)
    {
        var ff = NewPS(name, parent, M("P_Glow"));
        ff.transform.localPosition = pos;
        var m = ff.main;
        m.loop = true;
        m.playOnAwake = true;
        m.prewarm = true;
        m.duration = 5f;
        m.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.2f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.1f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 1f, 0.3f), new Color(0.9f, 1f, 0.5f));
        m.maxParticles = max;

        var e = ff.emission;
        e.enabled = true;
        e.rateOverTime = rate;

        var sh = ff.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = boxSize;

        var n = ff.noise;
        n.enabled = true;
        n.strength = 0.4f;
        n.frequency = 0.25f;
        n.scrollSpeed = 0.2f;

        var col = ff.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white,
            new Vector2(0f, 0f), new Vector2(0.15f, 1f), new Vector2(0.3f, 0.2f), new Vector2(0.45f, 1f),
            new Vector2(0.6f, 0.1f), new Vector2(0.75f, 1f), new Vector2(1f, 0f)));
    }

    // ================================================================ POST-PROCESSING

    static void BuildPostProcessing(Transform parent)
    {
        string path = SettingsDir + "/MatsuriPostProcess.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.9f);
        bloom.intensity.Override(1.4f);
        bloom.scatter.Override(0.75f);

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        var color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(0.4f);
        color.contrast.Override(15f);
        color.saturation.Override(15f);

        var split = profile.Add<SplitToning>(true);
        split.shadows.Override(new Color(0.3f, 0.4f, 0.8f));
        split.highlights.Override(new Color(1f, 0.7f, 0.4f));
        split.balance.Override(-20f);

        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.3f);
        vignette.smoothness.Override(0.4f);

        foreach (var component in profile.components)
            AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var go = new GameObject("GlobalVolume (Post-processing)");
        go.transform.SetParent(parent, false);
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = profile;
    }

    // ================================================================ PLAYER

    static GameObject BuildPlayer()
    {
        var player = new GameObject("Player");
        player.tag = "Player";
        player.transform.position = new Vector3(0f, 0.05f, -2f);

        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.3f;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(player.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 600f;
        cam.fieldOfView = 60f;
        cam.allowHDR = true;
        camGo.AddComponent<AudioListener>();
        var camData = cam.GetUniversalAdditionalCameraData();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        var controller = player.AddComponent<MatsuriPlayerController>();
        controller.cameraPivot = camGo.transform;

        return player;
    }
}
