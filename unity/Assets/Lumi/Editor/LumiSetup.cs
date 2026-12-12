using System.IO;
using System.Linq;
using Meta.XR.MRUtilityKit;
using Lumi;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

/// A teljes projekt felépítése kódból, hogy bármikor megismételhető legyen.
/// Parancssor: Unity -batchmode -quit -projectPath … -executeMethod LumiSetup.All
public static class LumiSetup
{
    const string Dir = "Assets/Lumi", Fbx = Dir + "/Model/Lumi.fbx", Gen = Dir + "/Generated";
    const string PrefabPath = Dir + "/Resources/Lumi.prefab", ScenePath = Dir + "/Lumi.unity";
    const string Core = "Packages/com.meta.xr.sdk.core/Prefabs/";

    [MenuItem("Lumi/Projekt felépítése")]
    public static void All()
    {
        foreach (var d in new[] { Gen, Dir + "/Resources" }) Directory.CreateDirectory(d);
        AssetDatabase.Refresh();
        Pipeline();
        ImportModel();
        BuildPrefab();
        BuildScene();
        AssetDatabase.SaveAssets();
        Debug.Log("LUMI_SETUP_OK");
    }

    static T Save<T>(T obj, string path) where T : Object
    {
        var old = AssetDatabase.LoadAssetAtPath<T>(path);
        if (old != null) { EditorUtility.CopySerialized(obj, old); return old; }
        AssetDatabase.CreateAsset(obj, path);
        return obj;
    }

    static void Pipeline()
    {
        string path = Gen + "/URP.asset";
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
        if (urp == null)
        {
            var data = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(data, Gen + "/URP_Renderer.asset");
            urp = UniversalRenderPipelineAsset.Create(data);
            AssetDatabase.CreateAsset(urp, path);
        }
        urp.msaaSampleCount = 4;
        urp.renderScale = 1.25f;                   // élesebb Lumi, tablet és felirat; a valódi szoba képén nem változtat
        urp.supportsHDR = false;
        urp.supportsCameraDepthTexture = false;
        urp.supportsCameraOpaqueTexture = false;
        EditorUtility.SetDirty(urp);
        GraphicsSettings.defaultRenderPipeline = urp;
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = urp;
        }
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;   // csak a 127.0.0.1-es agyhoz
    }

    static void ImportModel()
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        imp.animationType = ModelImporterAnimationType.Generic;
        imp.materialImportMode = ModelImporterMaterialImportMode.None;
        imp.importBlendShapes = true;
        imp.animationCompression = ModelImporterAnimationCompression.Optimal;
        var clips = imp.defaultClipAnimations;
        foreach (var c in clips)
        {
            c.name = c.takeName.Split('|').Last();
            c.loopTime = c.name is "Idle" or "Walk" or "Sit" or "Lie" or "Beg" or "Eat";
        }
        imp.clipAnimations = clips;
        imp.SaveAndReimport();
    }

    static AnimatorController Controller()
    {
        var clips = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name);
        string path = Gen + "/Lumi.controller";
        AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        var sm = ac.layers[0].stateMachine;
        var idle = sm.AddState("Idle");
        idle.motion = clips["Idle"];
        var walk = sm.AddState("Walk");
        walk.motion = clips["Walk"];
        walk.speed = 1.25f;
        sm.defaultState = idle;
        void Link(AnimatorState a, AnimatorState b, AnimatorConditionMode mode, float v)
        {
            var t = a.AddTransition(b);
            t.hasExitTime = false;
            t.duration = 0.18f;
            t.AddCondition(mode, v, "Speed");
        }
        Link(idle, walk, AnimatorConditionMode.Greater, 0.15f);
        Link(walk, idle, AnimatorConditionMode.Less, 0.1f);
        // kitartott pózok: addig tartanak, amíg a Pose értéke az övék
        ac.AddParameter("Pose", AnimatorControllerParameterType.Int);
        var poses = new[] { "Sit", "Lie", "Beg", "Eat" };
        for (int i = 0; i < poses.Length; i++)
        {
            var s = sm.AddState(poses[i]);
            s.motion = clips[poses[i]];
            var t = sm.AddAnyStateTransition(s);
            t.hasExitTime = false;
            t.duration = 0.35f;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.Equals, i + 1, "Pose");
            var back = s.AddTransition(idle);
            back.hasExitTime = false;
            back.duration = 0.35f;
            back.AddCondition(AnimatorConditionMode.NotEqual, i + 1, "Pose");
        }
        foreach (var g in LumiCharacter.Gestures)
        {
            ac.AddParameter(g, AnimatorControllerParameterType.Trigger);
            var s = sm.AddState(g);
            s.motion = clips[g];
            var t = sm.AddAnyStateTransition(s);
            t.hasExitTime = false;
            t.duration = 0.15f;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, g);
            var back = s.AddTransition(idle);
            back.hasExitTime = true;
            back.exitTime = 0.95f;
            back.duration = 0.12f;
            // megszakítás, ha közben elindul
            Link(s, walk, AnimatorConditionMode.Greater, 0.3f);
        }
        return ac;
    }

    static TextMesh Text(string name, Transform parent, Vector3 pos, float size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var tm = go.AddComponent<TextMesh>();
        tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.fontSize = 64;
        tm.characterSize = size;
        tm.anchor = TextAnchor.LowerCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = new Color(0.8f, 0.95f, 1);
        go.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
        return tm;
    }

    static Material Mat(string name, float solid)
    {
        var m = Save(new Material(Shader.Find("Lumi/Hologram")), $"{Gen}/{name}.mat");
        m.SetFloat("_Solid", solid);
        m.SetFloat("_Hologram", 0);
        m.renderQueue = solid > 0 ? 3001 : 3000;    // a szem és a száj az arc után
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Unlit(string name, Color c)
    {
        var m = Save(new Material(Shader.Find("Universal Render Pipeline/Unlit")), $"{Gen}/{name}.mat");
        m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void BuildPrefab()
    {
        Material holo = Mat("LumiHologram", 0);
        var root = new GameObject("Lumi");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Fbx));
        model.transform.SetParent(root.transform, false);
        var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
        // egyetlen anyag: hogy mi fényes, mi világít és mi leng, azt a háló UV-ja mondja meg
        var mesh = skin.sharedMesh;
        var mats = Enumerable.Repeat(holo, mesh.subMeshCount).ToArray();
        Debug.Log($"LUMI_MODEL almeshek={mats.Length} csucs={mesh.vertexCount} haromszog={mesh.triangles.Length / 3} " +
                  $"lengo={mesh.uv.Count(u => u.x > 0.5f)} alakkulcs={mesh.blendShapeCount} meret={mesh.bounds.size}");
        // az eltolások előjele: a zsinórok kifelé indulnak, tehát az eltolás x-e a csúcs x-ével együtt nő
        var vs = mesh.vertices; var u1 = mesh.uv2; var u2 = mesh.uv3;
        double same = 0, len = 0, wrong = 0;
        for (int i = 0; i < vs.Length && u1.Length == vs.Length && u2.Length == vs.Length; i++)
        {
            same += vs[i].x * -u1[i].x; len = System.Math.Max(len, new Vector3(u1[i].x, u1[i].y, u2[i].x).magnitude);
            if (mesh.uv[i].x < 0.001f && u1[i].sqrMagnitude > 1e-8f) wrong++;
        }
        Debug.Log($"LUMI_BUNDA eltolas={u1.Length}/{u2.Length} elojel={(same > 0 ? "jo" : "ROSSZ")} leghosszabb={len:F3} hibas={wrong} gyoker={skin.rootBone?.name} forgas={skin.transform.localEulerAngles} lepték={skin.transform.lossyScale.x}");
        skin.sharedMaterials = mats;
        skin.shadowCastingMode = ShadowCastingMode.Off;
        skin.updateWhenOffscreen = true;
        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = Controller();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var fur = root.AddComponent<Lumi.Bunda>();
        fur.skin = skin;
        fur.body = model.GetComponentsInChildren<Transform>().First(t => t.name == "Body");

        root.AddComponent<NavMeshAgent>().enabled = false;
        var audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 1;
        audio.minDistance = 0.6f;
        var c = root.AddComponent<LumiCharacter>();
        c.animator = animator;
        c.skin = skin;
        c.voice = audio;
        c.bubble = Text("Felirat", root.transform, new Vector3(0, 0.52f, 0), 0.0065f);
        c.bubble.gameObject.SetActive(false);
        var tab = c.tablet = root.AddComponent<LumiTablet>();
        tab.frameMaterial = Unlit("TabletKeret", new Color(0.1f, 0.11f, 0.13f));
        tab.screenMaterial = Unlit("TabletKijelzo", Color.white);
        var props = c.props = root.AddComponent<LumiProps>();
        props.lumi = c;
        props.material = Save(new Material(Shader.Find("Lumi/Targy")), Gen + "/Targy.mat");
        props.sound = root.AddComponent<AudioSource>();
        props.sound.playOnAwake = false;
        props.sound.spatialBlend = 1;
        props.sound.minDistance = 0.6f;
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
    }

    static GameObject Spawn(string path, Transform parent = null)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) throw new FileNotFoundException(path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    static void SetField(Object o, string field, System.Action<SerializedProperty> set)
    {
        var so = new SerializedObject(o);
        var p = so.FindProperty(field);
        if (p == null) throw new System.Exception($"{o.GetType().Name}.{field} nem található");
        set(p);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static OVRHand Hand(Transform anchor, int type)
    {
        var h = Spawn(Core + "OVRHandPrefab.prefab", anchor).GetComponent<OVRHand>();
        SetField(h, "HandType", p => p.intValue = type);
        return h;
    }

    static void BuildScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var rig = Spawn(Core + "OVRCameraRig.prefab").GetComponent<OVRCameraRig>();
        rig.EnsureGameObjectIntegrity();
        var eye = rig.centerEyeAnchor.GetComponent<Camera>();
        eye.clearFlags = CameraClearFlags.SolidColor;
        eye.backgroundColor = Color.clear;         // az átlátszó háttér helyén látszik a szoba
        eye.nearClipPlane = 0.05f;
        var mgr = rig.GetComponent<OVRManager>();
        mgr.isInsightPassthroughEnabled = true;
        mgr.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
        var pass = rig.gameObject.AddComponent<OVRPassthroughLayer>();

        var mruk = Spawn("Packages/com.meta.xr.mrutilitykit/Core/Tools/MRUK.prefab").GetComponent<MRUK>();
        mruk.SceneSettings.LoadSceneOnStartup = false;       // a LumiApp tölti be, engedélykérés után
        mruk.SceneSettings.DataSource = MRUK.SceneDataSource.Device;

        var room = new GameObject("Szoba").AddComponent<LumiRoom>();
        room.occluder = Save(new Material(Shader.Find("Lumi/Takaras")), Gen + "/Takaras.mat");
        var lumi = Spawn(PrefabPath).GetComponent<LumiCharacter>();
        lumi.user = lumi.tablet.user = rig.centerEyeAnchor;

        var grab = new[] { new GameObject("Bal csippentés").transform, new GameObject("Jobb csippentés").transform };
        lumi.props.hands = new(grab);

        var app = new GameObject("LumiApp");
        var brain = app.AddComponent<LumiBrain>();
        brain.lumi = lumi;
        brain.room = room;
        var camGo = new GameObject("Kamera");
        camGo.SetActive(false);                    // a hozzáadáskor se induljon el
        var access = camGo.AddComponent<Meta.XR.PassthroughCameraAccess>();
        access.enabled = false;
        camGo.SetActive(true);
        brain.photo = app.AddComponent<LumiCamera>();
        brain.photo.access = access;
        brain.web = app.AddComponent<LumiBrowser>();
        var ears = app.AddComponent<LumiEars>();
        ears.brain = brain;
        ears.lumi = lumi;
        ears.room = room;
        var home = ears.gameObject.AddComponent<LumiHome>();
        home.brain = ears.brain;
        home.room = room;
        ears.heard = Text("Hallott", rig.centerEyeAnchor, new Vector3(0, -0.36f, 1.2f), 0.0021f);
        ears.heard.color = new Color(0.75f, 0.8f, 0.85f, 0.7f);
        var main = app.AddComponent<LumiApp>();
        main.room = room;
        main.head = rig.centerEyeAnchor;
        main.status = Text("Állapot", rig.centerEyeAnchor, new Vector3(0, -0.15f, 1.2f), 0.004f);

        var unlit = Save(new Material(Shader.Find("Universal Render Pipeline/Unlit")), Gen + "/Jelolo.mat");
        unlit.SetColor("_BaseColor", new Color(0.3f, 0.85f, 1));
        EditorUtility.SetDirty(unlit);
        var line = new GameObject("Sugár").AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.004f;
        line.endWidth = 0.002f;
        line.sharedMaterial = unlit;
        line.shadowCastingMode = ShadowCastingMode.Off;
        var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = "Cél";
        Object.DestroyImmediate(marker.GetComponent<Collider>());
        marker.transform.localScale = new Vector3(0.16f, 0.002f, 0.16f);
        marker.GetComponent<MeshRenderer>().sharedMaterial = unlit;

        var ptr = app.AddComponent<LumiPointer>();
        ptr.brain = brain;
        ptr.room = room;
        ptr.rig = rig;
        ptr.props = lumi.props;
        ptr.grab = grab;
        ptr.leftHand = Hand(rig.leftHandAnchor, 0);
        ptr.rightHand = Hand(rig.rightHandAnchor, 1);
        ptr.line = line;
        ptr.marker = marker.transform;
        ptr.hologram = AssetDatabase.LoadAssetAtPath<Material>(Gen + "/LumiHologram.mat");
        ptr.label = Text("Mutatott", null, Vector3.zero, 0.0035f);
        ptr.label.anchor = TextAnchor.LowerCenter;
        ptr.label.color = new Color(1, 0.85f, 0.4f);

        var care = app.AddComponent<LumiCare>();
        var menu = app.AddComponent<LumiMenu>();
        menu.brain = brain;
        menu.care = care;
        menu.head = rig.centerEyeAnchor;
        menu.material = lumi.props.material;
        menu.tips = grab;
        brain.menu = ptr.menu = menu;
        brain.care = care;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    // ------------------------------------------------------------ Android
    /// Az Android Build Support modul kell hozzá.
    public static void Android()
    {
        var t = NamedBuildTarget.Android;
        PlayerSettings.companyName = "Lumi";
        PlayerSettings.productName = "Lumi";
        PlayerSettings.SetApplicationIdentifier(t, "com.lumi.puli");
        PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32;
        PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });

        var cfg = OVRProjectConfig.CachedProjectConfig;
        cfg.targetDeviceTypes = new() { OVRProjectConfig.DeviceType.Quest3, OVRProjectConfig.DeviceType.Quest3S };
        cfg.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
        cfg.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
        cfg.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
        cfg.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
        cfg.boundaryVisibilitySupport = OVRProjectConfig.FeatureSupport.Supported;     // a határoló rács kikapcsolható
        cfg.isPassthroughCameraAccessEnabled = true;       // fényképezés, külön engedéllyel
        OVRProjectConfig.CommitProjectConfig(cfg);

        const string key = "com.unity.xr.management.loader_settings";
        if (!EditorBuildSettings.TryGetConfigObject(key, out XRGeneralSettingsPerBuildTarget per))
        {
            Directory.CreateDirectory("Assets/XR");
            per = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(per, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(key, per, true);
        }
        if (!per.HasSettingsForBuildTarget(BuildTargetGroup.Android))
            per.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
        if (!per.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
            per.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
        var manager = per.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
        if (!manager.activeLoaders.Any(l => l is OpenXRLoader) &&
            !XRPackageMetadataStore.AssignLoader(manager, typeof(OpenXRLoader).FullName, BuildTargetGroup.Android))
            throw new System.Exception("Az OpenXR betöltő beállítása nem sikerült");

        UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
        var want = new[] { "com.meta.openxr.feature.metaxr", "com.meta.openxr.feature.foveation",
            "com.unity.openxr.feature.metaquest", "com.unity.openxr.feature.input.oculustouch",
            "com.unity.openxr.feature.input.metaquestplus" };
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        foreach (var id in want)
        {
            var f = UnityEditor.XR.OpenXR.Features.FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Android, id);
            Debug.Log($"LUMI_XR {id}: {(f != null ? "be" : "NINCS")}");
            if (f == null) continue;
            f.enabled = true;
            EditorUtility.SetDirty(f);
        }
        settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log("LUMI_ANDROID_OK");
    }

    public static void BuildApk()
    {
        Android();              // a beállítások mindig a kódból jönnek, ne egy régebbi futásból
        Directory.CreateDirectory("Build");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath }, locationPathName = "Build/Lumi.apk",
            target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None
        });
        Debug.Log($"LUMI_BUILD {r.summary.result} hibak={r.summary.totalErrors} meret={r.summary.totalSize}");
        if (r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
