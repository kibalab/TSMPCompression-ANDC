using System;
using System.IO;
using System.Linq;
using K13A.TSMP;
using K13A.TSMP.Udon;
using UdonSharp;
using UdonSharp.Compiler;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Editor;
using VRC.Core;
using VRC.SDKBase;
using VRC.SDK3.Editor;
using VRC.SDKBase.Editor;

public static class PaletteWorld
{
    public static void Build() => BuildLocal(false);
    public static void Test() => BuildLocal(true);

    public static void VerifyBundle()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-probeWorld");
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException("Specify -probeWorld <local .vrcw path>.");
        CheckScene(args[index + 1]);
    }

    private static void CheckScene(string path)
    {
        var bundle = AssetBundle.LoadFromFile(path);
        if (!bundle) throw new InvalidDataException("Cannot load world bundle " + path);
        try
        {
            var scenes = bundle.GetAllScenePaths();
            if (!bundle.isStreamedSceneAssetBundle || scenes.Length != 1)
                throw new InvalidDataException("Expected one scene in the local world bundle.");
            Debug.Log("ANDC verified world bundle: " + scenes[0] + " bytes=" + new FileInfo(path).Length);
        }
        finally { bundle.Unload(true); }
    }

    public static void Simulate()
    {
        PrepareScene();
        SessionState.SetBool("ANDCSim", true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void InitializeSimulation()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("ANDCSim", false)) return;
            SessionState.EraseBool("ANDCSim");
            double deadline = EditorApplication.timeSinceStartup + 40;
            bool passed = false;
            bool failed = false;
            Application.logMessageReceived += (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    failed = true;
                if (message.Contains("[CompressionProbe] PASS two GPU poses")) passed = true;
            };
            EditorApplication.update += Tick;
            void Tick()
            {
                if (!failed && !passed && EditorApplication.timeSinceStartup < deadline) return;
                EditorApplication.update -= Tick;
                bool active = VRC.SDK3.ClientSim.ClientSimMain.HasInstance() && Utilities.IsValid(Networking.LocalPlayer);
                bool success = active && passed && !failed;
                Debug.Log($"ANDC ClientSim passed={success} active={active} errors={failed}");
                EditorApplication.Exit(success ? 0 : 1);
            }
        };
    }

    private static void PrepareScene()
    {
        UpdateLayers.SetupEditorLayers();
        UpdateLayers.SetupCollisionLayerMatrix();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        const string path = "Assets/PaletteClientProbe.asset";
        var asset = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path);
        if (!asset)
        {
            asset = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
            asset.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/PaletteClientProbe.cs");
            AssetDatabase.CreateAsset(asset, path);
        }
        asset.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
        bool failed = false;
        Application.LogCallback record = (message, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception) failed = true;
        };
        Application.logMessageReceived += record;
        try { UdonSharpCompilerV1.CompileSync(new UdonSharpCompileOptions { IsEditorBuild = false }); }
        finally { Application.logMessageReceived -= record; }
        if (failed) throw new InvalidOperationException("Client UdonSharp compile failed");
        var scene = new GameObject("World").AddComponent<VRC.SDK3.Components.VRCSceneDescriptor>();
        if (!scene.GetComponent<VRC.Core.PipelineManager>()) scene.gameObject.AddComponent<VRC.Core.PipelineManager>();
        var spawn = new GameObject("Spawn").transform;
        spawn.position = new Vector3(0, 1, -2);
        scene.spawns = new[] { spawn };
        GameObject.CreatePrimitive(PrimitiveType.Plane).name = "Floor";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.kibalab.tsmp.core/Samples/TSMPController.prefab");
        var setup = ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<TSMPSetup>();
        setup.configureEncoder = false;
        setup.driveEncoderInEditor = false;
        setup.decoderSourceTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Frame0.asset");
        setup.ApplyNow();
        var assets = AssetDatabase.LoadAllAssetsAtPath("Assets/ProbeSkin.asset");
        var decoder = setup.GetComponentInChildren<TSMPDecoder>();
        decoder.shaderChannel = ShaderReceiveChannel.Channel0;
        decoder.applyEveryFrame = true;
        UdonSharpEditorUtility.CopyProxyToUdon(decoder);
        var mesh = new GameObject("GPU receiver", typeof(MeshRenderer), typeof(MeshFilter));
        mesh.GetComponent<MeshFilter>().sharedMesh = assets.OfType<Mesh>().Single();
        mesh.GetComponent<MeshRenderer>().sharedMaterial = assets.OfType<Material>().First(m => m.HasProperty("_TSMPSkinPalette"));
        var probe = mesh.AddUdonSharpComponent<PaletteClientProbe>();
        probe.decoder = decoder;
        probe.firstReference = JsonUtility.FromJson<Vector2>(File.ReadAllText("Assets/Frame0.json"));
        probe.secondReference = JsonUtility.FromJson<Vector2>(File.ReadAllText("Assets/Frame1.json"));
        probe.second = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Frame1.asset");
        probe.pose = assets.OfType<CustomRenderTexture>().Single(t => t.name == "Pose");
        probe.skin = assets.OfType<CustomRenderTexture>().Single(t => t.name == "Skin Matrices");
        probe.positions = assets.OfType<CustomRenderTexture>().Single(t => t.name == "Positions");
        UdonSharpEditorUtility.CopyProxyToUdon(probe);
        EditorSceneManager.SaveScene(scene.gameObject.scene, "Assets/PaletteWorld.unity");
        AssetDatabase.SaveAssets();
        var programs = UdonSharpProgramAsset.GetAllUdonSharpPrograms();
        if (programs.Any(p => p.GetRealProgram() == null || p.GetRealProgram().ByteCode.Length == 0))
            throw new InvalidOperationException("Invalid Udon program");
        Debug.Log("ANDC client programs: " + programs.Length);
    }

    private static async void BuildLocal(bool launch)
    {
        try
        {
            PrepareScene();
            EditorWindow.GetWindow<VRCSdkControlPanel>();
            if (!VRCSdkControlPanel.TryGetBuilder<IVRCSdkWorldBuilderApi>(out var builder))
                throw new InvalidOperationException("SDK builder unavailable");
            if (!builder.IsValidBuilder(out string message)) throw new InvalidOperationException(message);
            if (launch)
            {
                int clients = VRCSettings.NumClients;
                bool desktop = VRCSettings.ForceNoVR;
                try
                {
                    VRCSettings.NumClients = 1;
                    VRCSettings.ForceNoVR = true;
                    await builder.BuildAndTest();
                }
                finally
                {
                    VRCSettings.NumClients = clients;
                    VRCSettings.ForceNoVR = desktop;
                }
            }
            else
            {
                string bundle = await builder.Build();
                Debug.Log("ANDC local world " + bundle);
                CheckScene(bundle);
            }
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }
}
