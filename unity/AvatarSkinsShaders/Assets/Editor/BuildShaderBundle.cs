using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the shader bundle for avatar-skins (Windows 64 bit, like Pummel Party under Proton).
/// Usage: Unity -batchmode -nographics -quit -projectPath . -executeMethod BuildShaderBundle.Build [-out folder]
/// </summary>
public static class BuildShaderBundle
{
    public const string BundleName = "avatarskins.shaders";

    public static void Build()
    {
        string outDir = "Build";
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "-out")
                outDir = args[i + 1];
        Directory.CreateDirectory(outDir);

        var build = new AssetBundleBuild
        {
            assetBundleName = BundleName,
            assetNames = new[] { "Assets/AvatarSkins/AvatarSkinsToon.shader" },
        };
        var manifest = BuildPipeline.BuildAssetBundles(outDir, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle
            | BuildAssetBundleOptions.AssetBundleStripUnityVersion, // like the game's bundles (version 0.0.0), otherwise it refuses them
            BuildTarget.StandaloneWindows64);
        if (manifest == null)
        {
            Debug.LogError("Shader bundle: build failed");
            EditorApplication.Exit(1);
        }
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/AvatarSkins/AvatarSkinsToon.shader");
        if (shader == null || ShaderUtil.ShaderHasError(shader))
        {
            foreach (var m in ShaderUtil.GetShaderMessages(shader))
                Debug.LogError($"Shader: {m.message} ({m.file}:{m.line})");
            EditorApplication.Exit(1);
        }
        // Cross-check: load the bundle and find the shader in it (without the "AssetBundle" module the directory
        // object is missing and the game rejects the bundle as "not compatible")
        string path = Path.Combine(outDir, BundleName);
        var bundle = AssetBundle.LoadFromFile(path);
        bool ok = bundle != null && bundle.LoadAsset<Shader>("Assets/AvatarSkins/AvatarSkinsToon.shader") != null;
        if (bundle != null)
            bundle.Unload(true);
        if (!ok)
        {
            Debug.LogError("Shader bundle: cross-check failed, bundle not loadable or shader missing");
            EditorApplication.Exit(1);
        }
        Debug.Log("Shader bundle built: " + Path.GetFullPath(Path.Combine(outDir, BundleName)));
    }
}
