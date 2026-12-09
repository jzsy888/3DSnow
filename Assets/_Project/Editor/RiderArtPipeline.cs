using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowGame.Prototype.Editor
{
    public sealed class RiderArtImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Art/Rider01/Textures/")) return;
            var t = (TextureImporter)assetImporter;
            t.textureType = assetPath.Contains("_Normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.sRGBTexture = assetPath.Contains("_BaseColor");
            t.alphaSource = TextureImporterAlphaSource.FromInput;
            t.maxTextureSize = 2048; t.mipmapEnabled = true;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
            t.filterMode = FilterMode.Trilinear;
        }
        void OnPreprocessModel()
        {
            if (!assetPath.Contains("/Art/Rider01/")) return;
            var m = (ModelImporter)assetImporter;
            m.globalScale = 1; m.importCameras = false; m.importLights = false;
            m.materialImportMode = ModelImporterMaterialImportMode.None;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.importAnimation = assetPath.EndsWith("/Rider01.fbx");
            m.animationType = ModelImporterAnimationType.Generic;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.optimizeGameObjects = false;
            m.animationCompression = ModelImporterAnimationCompression.Off;
        }
    }

    public static class RiderArtPipeline
    {
        const string Folder = "Assets/_Project/Art/Rider01";
        public const string PrefabPath = Folder + "/Resources/Rider01.prefab";
        static readonly string[] Poses = { "Glide", "Brake", "Air", "Grab", "Land" };
        [MenuItem("SnowGame/Art/Rebuild Rider 01 Prefab")]
        public static void Setup()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Rider01.fbx");
            if (!asset) throw new Exception("Rider01.fbx is missing; run the Blender source builder first.");
            string matPath = Folder + "/Rider01_PBR.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", Texture("BaseColor"));
            mat.SetTexture("_BumpMap", Texture("Normal"));
            mat.SetTexture("_MetallicGlossMap", Texture("Mask"));
            mat.SetTexture("_OcclusionMap", Texture("Mask"));
            mat.SetFloat("_WorkflowMode", 1); mat.SetFloat("_Metallic", 1);
            mat.SetFloat("_Smoothness", 1); mat.SetFloat("_OcclusionStrength", .65f); mat.SetFloat("_BumpScale", .65f);
            mat.EnableKeyword("_NORMALMAP"); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); mat.EnableKeyword("_OCCLUSIONMAP");
            mat.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            EditorUtility.SetDirty(mat);

            string controllerPath = Folder + "/Rider01.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var clips = AssetDatabase.LoadAllAssetsAtPath(Folder + "/Rider01.fbx").OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
            var machine = controller.layers[0].stateMachine;
            foreach (string name in Poses)
            {
                var clip = clips.FirstOrDefault(c => c.name == name || c.name.EndsWith("|" + name));
                if (!clip) throw new Exception("Missing exported clip " + name + "; got " + string.Join(",", clips.Select(c => c.name)));
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name) ?? machine.AddState(name);
                state.motion = clip;
                if (name == "Glide") machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller);
            var root = new GameObject("Rider01");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.transform.SetParent(root.transform, false);
            model.transform.localRotation = Quaternion.Euler(0, 90, 0);
            var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials = Enumerable.Repeat(mat, renderer.sharedMaterials.Length).ToArray();
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
            var skinned = root.GetComponentInChildren<SkinnedMeshRenderer>();
            if (!skinned || skinned.bones.Length < 10 || skinned.sharedMesh.boneWeights.Length == 0)
                throw new Exception("Missing imported skin weights / skeleton");
            var poseMesh = new Mesh();
            var glide = clips.First(c => c.name == "Glide" || c.name.EndsWith("|Glide"));
            var grab = clips.First(c => c.name == "Grab" || c.name.EndsWith("|Grab"));
            glide.SampleAnimation(model, .5f); skinned.BakeMesh(poseMesh);
            var standingVertices = poseMesh.vertices;
            grab.SampleAnimation(model, .5f); skinned.BakeMesh(poseMesh);
            var grabVertices = poseMesh.vertices;
            float largestDeformation = 0;
            for (int i = 0; i < standingVertices.Length; ++i)
                largestDeformation = Mathf.Max(largestDeformation, Vector3.Distance(standingVertices[i], grabVertices[i]));
            UnityEngine.Object.DestroyImmediate(poseMesh);
            if (largestDeformation < .1f || float.IsNaN(largestDeformation))
                throw new Exception("Imported grab animation does not deform the skinned mesh");
            animator.Rebind();
            if (!AssetDatabase.IsValidFolder(Folder + "/Resources")) AssetDatabase.CreateFolder(Folder, "Resources");
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            var bounds = root.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a,b) => { a.Encapsulate(b); return a; });
            if (bounds.size.y < 1 || bounds.size.y > 2.2f || bounds.size.z < 1.3f || bounds.size.x > 1.6f)
                throw new Exception("Unexpected imported rider dimensions " + bounds.size);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("TestResults");
            File.WriteAllText("TestResults/rider-import.txt", "RIDER_IMPORT_OK\nBounds: " + bounds.size + "\nGrab vertex displacement: " + largestDeformation + "\nClips: " + string.Join(", ", clips.Select(c => c.name)));
            Debug.Log("RIDER_IMPORT_OK " + bounds.size);
        }
        static Texture2D Texture(string suffix)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Textures/T_Rider01_" + suffix + ".png");
            if (!texture) throw new Exception("Missing PBR texture " + suffix);
            return texture;
        }
        public static void SetupAndTest()
        {
            Setup();
            SessionState.SetBool("SnowGame.RequireRider", true);
            PrototypeSmoke.RunSkills();
        }
        public static void RenderPreview()
        {
            RenderPose("Glide");
            RenderPose("Grab");
        }
        static void RenderPose(string pose)
        {
            Setup();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            var animator = root.GetComponentInChildren<Animator>();
            animator.Rebind(); animator.Play(pose); animator.Update(.5f);
            var sun = new GameObject("Preview sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.2f;
            sun.transform.rotation = Quaternion.Euler(40, -35, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .6f, .7f);
            var camera = new GameObject("Preview camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(3, 2.15f, 4);
            camera.transform.LookAt(new Vector3(0, .8f, 0));
            camera.orthographic = true; camera.orthographicSize = 1.12f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.73f,.82f,.87f);
            var target = new RenderTexture(1000, 1000, 24); camera.targetTexture = target;
            camera.Render(); RenderTexture.active = target;
            var image = new Texture2D(1000, 1000, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1000, 1000), 0, 0); image.Apply();
            Directory.CreateDirectory("TestResults"); File.WriteAllBytes("TestResults/rider-unity" + (pose == "Glide" ? "" : "-grab") + ".png", image.EncodeToPNG());
            RenderTexture.active = null; camera.targetTexture = null; target.Release();
            UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("RIDER_PREVIEW_WRITTEN");
        }
    }
}
