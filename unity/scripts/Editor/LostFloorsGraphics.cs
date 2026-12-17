// Lost Floors: one-click graphics upgrade.
// Menu: Lost Floors > 1. Make Graphics Awesome   (textures, lamps, fog, effects, Quest settings, then bakes the lighting)
//       Lost Floors > 2. Bake Lighting Again      (after you move rooms around)
//
// Rooms and maps exported from the web game carry labelled materials:
//   ph~<polyhaven id>~<tiling x>~<tiling y>~<r>~<g>~<b>   -> real photo-scanned textures (CC0, Poly Haven)
//   glow~<hex color>~<strength>                         -> glowing lamps (each one also gets a baked light)
// Textures are downloaded once into Assets/LostFloors/Textures.

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class LostFloorsGraphics
{
    const string Root = "Assets/LostFloors";
    const string TexDir = Root + "/Textures";
    const string MatDir = Root + "/Materials";
    const string Res = "2k";

    // ---------- Menu ----------

    [MenuItem("Lost Floors/1. Make Graphics Awesome", false, 1)]
    public static void MakeAwesome()
    {
        if (!EditorUtility.DisplayDialog("Make Graphics Awesome",
            "This will:\n\n" +
            "- download real photo textures (needs internet)\n" +
            "- put them on your rooms and maps\n" +
            "- add lamp lights, fog, reflections and camera effects\n" +
            "- set good Quest settings\n" +
            "- bake the lighting (can take a few minutes)\n\n" +
            "A backup copy of your scene is saved first.", "Go!", "Cancel")) return;

        try
        {
            BackupScene();
            Directory.CreateDirectory(TexDir);
            Directory.CreateDirectory(MatDir);
            var fbxs = FindRoomModels();
            PrepareImport(fbxs);
            var mats = BuildMaterials(fbxs);
            if (mats == null) return;
            RemapMaterials(fbxs, mats);
            SetupScene();
            QuestSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }
        finally { EditorUtility.ClearProgressBar(); }

        Bake();
        EditorUtility.DisplayDialog("Done!",
            "Textures, lamps, fog and effects are in.\n\n" +
            "The lighting is now baking. Watch the bar in the bottom-right corner of Unity. " +
            "When it finishes, the rooms will light up.", "OK");
    }

    [MenuItem("Lost Floors/2. Bake Lighting Again", false, 2)]
    public static void Bake()
    {
        var ls = new LightingSettings
        {
            name = "LostFloorsLighting",
            bakedGI = true,
            realtimeGI = false,
            lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
            lightmapResolution = 8f,
            lightmapPadding = 2,
            lightmapMaxSize = 2048,
            directionalityMode = LightmapsMode.NonDirectional,
            maxBounces = 2,
            directSampleCount = 32,
            indirectSampleCount = 256,
            environmentSampleCount = 64,
            ao = true,
            aoMaxDistance = 0.6f,
            filteringMode = LightingSettings.FilterMode.Auto,
            mixedBakeMode = MixedLightingMode.Subtractive,
        };
        string path = Root + "/LostFloorsLighting.lighting";
        Directory.CreateDirectory(Root);
        var old = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        if (old != null) { EditorUtility.CopySerialized(ls, old); ls = old; }
        else AssetDatabase.CreateAsset(ls, path);
        Lightmapping.lightingSettings = ls;
        Lightmapping.BakeAsync();
    }

    [MenuItem("Lost Floors/Brighter", false, 20)]
    public static void Brighter() { Brightness(1); }

    [MenuItem("Lost Floors/Darker", false, 21)]
    public static void Darker() { Brightness(-1); }

    // Instant: no bake needed. Changes the dark fill light, fog and camera exposure.
    static void Brightness(int dir)
    {
        float k = dir > 0 ? 1.6f : 1f / 1.6f;
        var a = RenderSettings.ambientLight;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(Mathf.Clamp(a.r * k, 0.01f, 1f), Mathf.Clamp(a.g * k, 0.01f, 1f), Mathf.Clamp(a.b * k, 0.01f, 1f));
        RenderSettings.fogDensity = Mathf.Clamp(RenderSettings.fogDensity / k, 0.003f, 0.08f);
        var fc = RenderSettings.fogColor;
        RenderSettings.fogColor = new Color(Mathf.Clamp01(fc.r * k), Mathf.Clamp01(fc.g * k), Mathf.Clamp01(fc.b * k));
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Root + "/LostFloorsPost.asset");
        if (profile != null && profile.TryGet(out ColorAdjustments ca))
        {
            ca.postExposure.Override(Mathf.Clamp(ca.postExposure.value + 0.5f * dir, -2f, 3f));
            EditorUtility.SetDirty(profile);
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        SceneView.RepaintAll();
        Debug.Log("Lost Floors: " + (dir > 0 ? "brighter" : "darker") + ". Fill light " + RenderSettings.ambientLight + ", press Ctrl+S to keep it.");
    }

    // ---------- Steps ----------

    static void BackupScene()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path))
        {
            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Lobby.unity");
            scene = EditorSceneManager.GetActiveScene();
        }
        else EditorSceneManager.SaveScene(scene);
        string backup = Path.GetDirectoryName(scene.path).Replace('\\', '/') + "/" + scene.name + "_BeforeGraphics.unity";
        if (!File.Exists(backup)) AssetDatabase.CopyAsset(scene.path, backup);
    }

    static List<string> FindRoomModels()
    {
        var list = new List<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:Model"))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            string n = Path.GetFileName(p);
            if (p.EndsWith(".fbx") && (n.StartsWith("room_") || n.StartsWith("map_"))) list.Add(p);
        }
        return list;
    }

    // Name materials by their own names (not texture names) and add lightmap UVs.
    static void PrepareImport(List<string> fbxs)
    {
        for (int i = 0; i < fbxs.Count; i++)
        {
            EditorUtility.DisplayProgressBar("Lost Floors", "Getting " + Path.GetFileName(fbxs[i]) + " ready", (float)i / fbxs.Count);
            var imp = AssetImporter.GetAtPath(fbxs[i]) as ModelImporter;
            if (imp == null) continue;
            bool changed = false;
            if (imp.materialName != ModelImporterMaterialName.BasedOnMaterialName) { imp.materialName = ModelImporterMaterialName.BasedOnMaterialName; changed = true; }
            if (!imp.generateSecondaryUV) { imp.generateSecondaryUV = true; changed = true; }
            if (imp.materialImportMode == ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; changed = true; }
            if (changed) imp.SaveAndReimport();
        }
    }

    static Dictionary<string, Material> BuildMaterials(List<string> fbxs)
    {
        var names = new HashSet<string>();
        foreach (var p in fbxs)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p))
                if (o is Material m && IsOurs(m.name)) names.Add(m.name);
            var imp = AssetImporter.GetAtPath(p) as ModelImporter;   // already swapped on an earlier run
            if (imp != null)
                foreach (var kv in imp.GetExternalObjectMap())
                    if (kv.Key.type == typeof(Material) && IsOurs(kv.Key.name)) names.Add(kv.Key.name);
        }

        if (names.Count == 0)
        {
            EditorUtility.DisplayDialog("Lost Floors", "Couldn't find the new room files. Ask Claude to copy them into the project again.", "OK");
            return null;
        }

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var result = new Dictionary<string, Material>();
        int k = 0;
        foreach (var name in names)
        {
            EditorUtility.DisplayProgressBar("Lost Floors", "Making material " + name, (float)k++ / names.Count);
            var parts = name.Split('~');
            string file = MatDir + "/" + Safe(name) + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(file);
            bool isNew = mat == null;
            if (isNew) mat = new Material(lit);
            mat.shader = lit;
            mat.enableInstancing = true;

            if (parts[0] == "ph" && parts.Length >= 7)
            {
                string id = parts[1];
                var tex = GetPhotoTextures(id);
                if (tex == null) { if (isNew) Object.DestroyImmediate(mat); continue; }
                float tx = F(parts[2]), ty = F(parts[3]);
                var tint = new Color(Mathf.Clamp01(F(parts[4]) / 100f), Mathf.Clamp01(F(parts[5]) / 100f), Mathf.Clamp01(F(parts[6]) / 100f));
                mat.SetTexture("_BaseMap", tex[0]);
                mat.SetTextureScale("_BaseMap", new Vector2(tx, ty));
                mat.SetColor("_BaseColor", tint);
                mat.SetTexture("_BumpMap", tex[1]);
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_MetallicGlossMap", tex[2]);
                mat.SetFloat("_Smoothness", 1f);
                mat.SetFloat("_Metallic", 0f);
                mat.SetFloat("_SmoothnessTextureChannel", 0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else if (parts[0] == "glow" && parts.Length >= 3)
            {
                ColorUtility.TryParseHtmlString("#" + parts[1], out Color c);
                float s = Mathf.Max(0.5f, F(parts[2]) / 100f);
                mat.SetColor("_BaseColor", c);
                mat.SetColor("_EmissionColor", c * (2.5f * s));
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
                mat.SetFloat("_Smoothness", 0.6f);
            }
            else { if (isNew) Object.DestroyImmediate(mat); continue; }

            if (isNew) AssetDatabase.CreateAsset(mat, file); else EditorUtility.SetDirty(mat);
            result[name] = mat;
        }
        AssetDatabase.SaveAssets();
        return result;
    }

    static void RemapMaterials(List<string> fbxs, Dictionary<string, Material> mats)
    {
        for (int i = 0; i < fbxs.Count; i++)
        {
            EditorUtility.DisplayProgressBar("Lost Floors", "Putting textures on " + Path.GetFileName(fbxs[i]), (float)i / fbxs.Count);
            var imp = AssetImporter.GetAtPath(fbxs[i]) as ModelImporter;
            if (imp == null) continue;
            bool changed = false;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbxs[i]))
                if (o is Material m && mats.TryGetValue(m.name, out var ours))
                {
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), ours);
                    changed = true;
                }
            if (changed) imp.SaveAndReimport();
        }
    }

    // Downloads diffuse, normal and roughness from Poly Haven; makes a smoothness mask for URP.
    static Texture2D[] GetPhotoTextures(string id)
    {
        string dif = TexDir + "/" + id + "_diff.jpg", nor = TexDir + "/" + id + "_nor.jpg", mask = TexDir + "/" + id + "_mask.png";
        if (!File.Exists(dif) && !Download(Url(id, "diff"), dif)) return null;
        if (!File.Exists(nor) && !Download(Url(id, "nor_gl"), nor)) return null;
        if (!File.Exists(mask))
        {
            byte[] rough = Fetch(Url(id, "rough"));
            if (rough == null) return null;
            var r = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            r.LoadImage(rough);
            var px = r.GetPixels32();
            for (int i = 0; i < px.Length; i++) { byte a = (byte)(255 - px[i].r); px[i] = new Color32(0, 0, 0, (byte)(a * 0.85f)); }
            var outT = new Texture2D(r.width, r.height, TextureFormat.RGBA32, false, true);
            outT.SetPixels32(px); outT.Apply();
            File.WriteAllBytes(mask, outT.EncodeToPNG());
            Object.DestroyImmediate(r); Object.DestroyImmediate(outT);
        }
        AssetDatabase.ImportAsset(dif); AssetDatabase.ImportAsset(nor); AssetDatabase.ImportAsset(mask);
        SetupTex(dif, TextureImporterType.Default, true);
        SetupTex(nor, TextureImporterType.NormalMap, false);
        SetupTex(mask, TextureImporterType.Default, false);
        return new[]
        {
            AssetDatabase.LoadAssetAtPath<Texture2D>(dif),
            AssetDatabase.LoadAssetAtPath<Texture2D>(nor),
            AssetDatabase.LoadAssetAtPath<Texture2D>(mask),
        };
    }

    static void SetupTex(string path, TextureImporterType type, bool srgb)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) return;
        ti.textureType = type;
        ti.sRGBTexture = srgb;
        ti.anisoLevel = 8;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.mipmapEnabled = true;
        ti.maxTextureSize = 2048;
        var android = ti.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = 1024;
        android.format = TextureImporterFormat.ASTC_6x6;
        ti.SetPlatformTextureSettings(android);
        ti.SaveAndReimport();
    }

    static string Url(string id, string kind) =>
        "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/" + Res + "/" + id + "/" + id + "_" + kind + "_" + Res + ".jpg";

    static bool Download(string url, string file)
    {
        var data = Fetch(url);
        if (data == null) return false;
        File.WriteAllBytes(file, data);
        return true;
    }

    static byte[] Fetch(string url)
    {
        using (var req = UnityWebRequest.Get(url))
        {
            var op = req.SendWebRequest();
            while (!op.isDone)
            {
                if (EditorUtility.DisplayCancelableProgressBar("Lost Floors", "Downloading " + Path.GetFileName(url), req.downloadProgress))
                { req.Abort(); return null; }
                System.Threading.Thread.Sleep(30);
            }
            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("Lost Floors: couldn't download " + url + " (" + req.error + ")");
                return null;
            }
            return req.downloadHandler.data;
        }
    }

    static void SetupScene()
    {
        EditorUtility.DisplayProgressBar("Lost Floors", "Lamps, fog and effects", 0.9f);

        // Dark, foggy horror look
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.025f, 0.025f, 0.03f);
        RenderSettings.fogDensity = 0.022f;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.09f, 0.09f, 0.1f);
        RenderSettings.skybox = null;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;

        // Moonlight instead of sunlight
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional)
            {
                l.color = new Color(0.55f, 0.62f, 0.85f);
                l.intensity = 0.25f;
                l.lightmapBakeType = LightmapBakeType.Baked;
                l.shadows = LightShadows.Soft;
            }

        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
        }

        // Rooms and maps: static (for baking), lamps get lights, each room gets a reflection probe
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (!(go.name.StartsWith("room_") || go.name.StartsWith("map_"))) continue;
            ClearMaterialOverrides(go);
            var flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                        StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
            AddLampLights(go);
            AddReflectionProbe(go);
        }

        AddVolume();
    }

    // Unity AI may have put its own materials on the rooms; ours replace them (your backup scene keeps the old look).
    static void ClearMaterialOverrides(GameObject root)
    {
        if (!PrefabUtility.IsPartOfPrefabInstance(root)) return;
        var mods = PrefabUtility.GetPropertyModifications(root);
        if (mods == null) return;
        var keep = new List<PropertyModification>();
        foreach (var m in mods) if (!m.propertyPath.StartsWith("m_Materials")) keep.Add(m);
        if (keep.Count != mods.Length) PrefabUtility.SetPropertyModifications(root, keep.ToArray());
    }

    static void AddLampLights(GameObject room)
    {
        var old = room.transform.Find("Claude Lamp Lights");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var holder = new GameObject("Claude Lamp Lights");
        holder.transform.SetParent(room.transform, false);

        var done = new List<Vector3>();
        foreach (var r in room.GetComponentsInChildren<MeshRenderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || !m.name.StartsWith("glow")) continue;
                var b = r.bounds;
                if (b.size.magnitude > 6f) break;   // big glowing things (signs, screens) light themselves
                var p = b.center - Vector3.up * (b.extents.y + 0.15f);
                bool near = false;
                foreach (var q in done) if ((q - p).sqrMagnitude < 2.5f * 2.5f) { near = true; break; }
                if (near || done.Count >= 80) break;
                done.Add(p);
                var lg = new GameObject("Lamp Light");
                lg.transform.SetParent(holder.transform, false);
                lg.transform.position = p;
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = Color.Lerp(m.GetColor("_BaseColor"), new Color(1f, 0.9f, 0.7f), 0.5f);
                l.intensity = 2.2f;
                l.range = 7f;
                l.lightmapBakeType = LightmapBakeType.Baked;
                l.shadows = LightShadows.Soft;
                break;
            }
    }

    static void AddReflectionProbe(GameObject room)
    {
        var old = room.transform.Find("Claude Reflection Probe");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var rs = room.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        var go = new GameObject("Claude Reflection Probe");
        go.transform.SetParent(room.transform, false);
        go.transform.position = new Vector3(b.center.x, Mathf.Min(b.min.y + 1.6f, b.center.y), b.center.z);
        var p = go.AddComponent<ReflectionProbe>();
        p.mode = ReflectionProbeMode.Baked;
        p.size = b.size + Vector3.one;
        p.center = b.center - go.transform.position;
        p.resolution = 128;
        p.boxProjection = true;
        p.hdr = false;
    }

    static void AddVolume()
    {
        string path = Root + "/LostFloorsPost.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }

        var tm = Get<Tonemapping>(profile);
        tm.mode.Override(TonemappingMode.ACES);
        var bloom = Get<Bloom>(profile);
        bloom.threshold.Override(0.9f);
        bloom.intensity.Override(0.8f);
        bloom.scatter.Override(0.6f);
        bloom.highQualityFiltering.Override(false);
        var vig = Get<Vignette>(profile);
        vig.intensity.Override(0.32f);
        vig.smoothness.Override(0.45f);
        vig.color.Override(Color.black);
        var ca = Get<ColorAdjustments>(profile);
        ca.postExposure.Override(0.6f);
        ca.contrast.Override(18f);
        ca.saturation.Override(-18f);
        ca.colorFilter.Override(new Color(0.92f, 0.96f, 1f));
        EditorUtility.SetDirty(profile);

        var go = GameObject.Find("Claude Graphics Volume");
        if (go == null) go = new GameObject("Claude Graphics Volume");
        var v = go.GetComponent<Volume>();
        if (v == null) v = go.AddComponent<Volume>();
        v.isGlobal = true;
        v.priority = 50;
        v.sharedProfile = profile;
    }

    static T Get<T>(VolumeProfile p) where T : VolumeComponent
    {
        if (!p.TryGet(out T c))
        {
            c = p.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, p);
        }
        c.active = true;
        return c;
    }

    static void QuestSettings()
    {
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
        {
            var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (a == null) continue;
            bool mobile = a.name.Contains("Mobile");
            a.msaaSampleCount = 4;
            a.renderScale = mobile ? 1.1f : 1f;
            a.supportsHDR = !mobile;      // Quest: HDR off is much faster
            a.shadowDistance = 30f;
            EditorUtility.SetDirty(a);
        }
    }

    // ---------- Helpers ----------

    static bool IsOurs(string n) => n.StartsWith("ph~") || n.StartsWith("glow~");

    static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    static string Safe(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Replace('~', '_');
    }
}
