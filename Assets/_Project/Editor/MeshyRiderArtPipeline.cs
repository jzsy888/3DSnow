using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SnowGame.Prototype.Editor
{
    public sealed class MeshyRiderImporter : AssetPostprocessor
    {
        const string Folder = "Assets/_Project/Art/MeshyRider/";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder + "Textures/", StringComparison.Ordinal)) return;
            var texture = (TextureImporter)assetImporter;
            texture.textureType = assetPath.EndsWith("_Normal.png", StringComparison.Ordinal)
                ? TextureImporterType.NormalMap : TextureImporterType.Default;
            texture.sRGBTexture = assetPath.EndsWith("_BaseColor.png", StringComparison.Ordinal);
            texture.maxTextureSize = 2048;
            texture.mipmapEnabled = true;
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            texture.filterMode = FilterMode.Trilinear;
        }

        void OnPreprocessModel()
        {
            if (assetPath != Folder + "MeshyRider.fbx") return;
            var model = (ModelImporter)assetImporter;
            model.globalScale = 1;
            model.importCameras = false;
            model.importLights = false;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importNormals = ModelImporterNormals.Import;
            model.importTangents = ModelImporterTangents.CalculateMikk;
            model.importAnimation = true;
            model.animationType = ModelImporterAnimationType.Generic;
            model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            model.optimizeGameObjects = false;
            model.animationCompression = ModelImporterAnimationCompression.Off;
        }
    }

    public static class MeshyRiderArtPipeline
    {
        const string Folder = "Assets/_Project/Art/MeshyRider";
        const string ModelPath = Folder + "/MeshyRider.fbx";
        static readonly string[] Actions = { "Glide", "Brake", "Air", "Grab", "Land", "Crouch", "CarveLight", "CarveMedium", "CarveHeavy", "CarveLightLeft", "CarveLightRight", "CarveMediumLeft", "CarveMediumRight", "CarveHeavyLeft", "CarveHeavyRight", "MethodAir", "Spin180Right", "Spin180Left" };

        [InitializeOnLoadMethod]
        static void EnsureFreestyleClips()
        {
            EditorApplication.delayCall += () =>
            {
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "/MeshyRider.controller");
                if (!controller || controller.layers[0].stateMachine.states.Any(item => item.state.name == "CarveHeavyRight")) return;
                try { Setup(); }
                catch (Exception error) { Debug.LogError("Meshy Rider freestyle import failed: " + error); }
            };
        }

        [MenuItem("SnowGame/Art/Rebuild Meshy Rider Prefab")]
        public static void Setup()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (!importer) throw new Exception("MeshyRider.fbx is missing");
            var definitions = importer.defaultClipAnimations;
            if (definitions.Length < Actions.Length)
                throw new Exception("Expected " + Actions.Length + " actions in MeshyRider.fbx, got " + definitions.Length);
            foreach (var definition in definitions)
                definition.loopTime = !definition.name.EndsWith("Land", StringComparison.Ordinal)
                    && !definition.name.Contains("Spin180");
            importer.clipAnimations = definitions;
            importer.SaveAndReimport();

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
                .Where(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();
            foreach (var action in Actions)
                if (!clips.Any(clip => Matches(clip, action)))
                    throw new Exception("Missing " + action + "; found " + string.Join(", ", clips.Select(clip => clip.name)));

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new Exception("URP Lit shader is unavailable");
            var body = Material(Folder + "/MeshyRider_PBR.mat", shader);
            body.SetColor("_BaseColor", Color.white);
            body.SetTexture("_BaseMap", Texture("BaseColor"));
            body.SetTexture("_BumpMap", Texture("Normal"));
            body.SetTexture("_MetallicGlossMap", Texture("Mask"));
            body.SetTexture("_OcclusionMap", Texture("Mask"));
            body.SetFloat("_Metallic", 1);
            body.SetFloat("_Smoothness", 1);
            body.SetFloat("_BumpScale", .7f);
            body.EnableKeyword("_NORMALMAP");
            body.EnableKeyword("_METALLICSPECGLOSSMAP");
            body.EnableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(body);
            var board = Material(Folder + "/MeshyRider_Board.mat", shader);
            board.SetColor("_BaseColor", new Color(.035f, .075f, .11f));
            board.SetFloat("_Metallic", .15f);
            board.SetFloat("_Smoothness", .35f);
            EditorUtility.SetDirty(board);

            var controllerPath = Folder + "/MeshyRider.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine = controller.layers[0].stateMachine;
            foreach (var action in Actions)
            {
                var state = machine.states.Select(item => item.state).FirstOrDefault(item => item.name == action)
                    ?? machine.AddState(action);
                state.motion = clips.First(clip => Matches(clip, action));
                if (action == "Glide") machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller);

            var root = new GameObject("MeshyRider");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                model.transform.SetParent(root.transform, false);
                model.transform.localRotation = Quaternion.Euler(0, 90, 0);
                var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>();
                var bodySkin = skins.FirstOrDefault(skin => skin.name.Contains("Body"));
                if (!bodySkin || bodySkin.bones.Length < 15 || bodySkin.sharedMesh.boneWeights.Length == 0)
                    throw new Exception("Imported body is missing its skin or bones");
                foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                {
                    renderer.sharedMaterial = renderer.name.Contains("Board") ? board : body;
                    if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
                }
                const string resources = Folder + "/Resources";
                if (!AssetDatabase.IsValidFolder(resources)) AssetDatabase.CreateFolder(Folder, "Resources");
                PrefabUtility.SaveAsPrefabAsset(root, resources + "/MeshyRider.prefab");
                var report = "MESHY_RIDER_IMPORT_OK\n" +
                    "Bones: " + bodySkin.bones.Length + "\n" +
                    "Body vertices: " + bodySkin.sharedMesh.vertexCount + "\n" +
                    "Clips: " + string.Join(", ", clips.Select(clip => clip.name)) + "\n";
                Directory.CreateDirectory("TestResults");
                File.WriteAllText("TestResults/meshy-rider-import.txt", report);
                Debug.Log(report);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
        }

        public static void SetupAndTest()
        {
            Setup();
            SessionState.SetBool("SnowGame.RequireRider", true);
            PrototypeSmoke.RunSkills();
        }

        static bool Matches(AnimationClip clip, string action) =>
            clip.name == action || clip.name.EndsWith("|" + action, StringComparison.Ordinal);

        static Material Material(string path, Shader shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Texture2D Texture(string suffix)
        {
            var path = Folder + "/Textures/T_MeshyRider_" + suffix + ".png";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!texture) throw new Exception("Missing texture " + path);
            return texture;
        }
    }
}
