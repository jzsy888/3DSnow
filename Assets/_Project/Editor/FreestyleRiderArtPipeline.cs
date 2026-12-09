using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowGame.Prototype.Editor
{
    public static class FreestyleRiderArtPipeline
    {
        const string Folder = "Assets/_Project/Art/Rider";
        const string Clips = Folder + "/Animations";
        const string ControllerPath = Folder + "/FreestyleRider.controller";
        const string PrefabPath = Folder + "/Resources/FreestyleRider.prefab";
        const string MirrorPath = Folder + "/Resources/FreestyleRiderRightFoot.asset";
        const string Glide = "Glide";
        const string Air = "Air";
        const string Charge = "CrouchCharge";

        static readonly string[] Turns = {
            "Left_Carve_Heavy", "Left_Carve_Medium", "Left_Carve_Light",
            "Right_Carve_Light", "Right_Carve_Medium", "Right_Carve_Heavy"
        };
        static readonly string[] Actions = {
            "Takeoff", Air, "MethodEnter", "MethodHold", "MethodRelease", "Land", "Stumble", "Fall", "GroundSwitch", "BrakeEnter"
        };

        [MenuItem("SnowGame/Art/Rebuild Freestyle Rider")]
        public static void Setup()
        {
            if (!AssetDatabase.IsValidFolder(Clips)) AssetDatabase.CreateFolder(Folder, "Animations");
            if (!AssetDatabase.IsValidFolder(Folder + "/Resources")) AssetDatabase.CreateFolder(Folder, "Resources");
            // Use the source take's skinned mesh, which includes the same toe and board paths as the animation FBXs.
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Ride@Glide.FBX");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "FreestyleRider";
            try
            {
                var rig = model.AddComponent<FreestyleRiderRig>();
                var baker = new Baker(model, rig);
                var clips = baker.Build();
                var animator = model.GetComponent<Animator>();
                if (!animator) animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = SetupController(clips);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                clips[Glide].SampleAnimation(model, 0);
                var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
                SaveMirroredMesh(skin.sharedMesh);
                skin.updateWhenOffscreen = true;
                var materials = skin.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = RiderMaterial(materials[i]);
                skin.sharedMaterials = materials;
                PrefabUtility.SaveAsPrefabAsset(model, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("FREESTYLE_RIDER_REBUILT " + clips.Count + " animation clips");
            }
            finally { Object.DestroyImmediate(model); }
        }

        [MenuItem("SnowGame/Art/Rebuild Right-Foot Rider Mesh")]
        public static void RebuildRightFootMesh()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            SaveMirroredMesh(prefab.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("SnowGame/Art/Rebuild Ground Switch")]
        public static void RebuildGroundSwitch()
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                new Baker(model, model.GetComponent<FreestyleRiderRig>()).BuildGroundSwitch();
                var clips = AssetDatabase.FindAssets("t:AnimationClip", new[] { Clips })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(guid)))
                    .ToDictionary(clip => clip.name);
                SetupController(clips);
                AssetDatabase.SaveAssets();
                Debug.Log("GROUND_SWITCH_REBUILT");
            }
            finally { Object.DestroyImmediate(model); }
        }

        [MenuItem("SnowGame/Art/Rebuild Brake Stop")]
        public static void RebuildBrakeStop()
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                new Baker(model, model.GetComponent<FreestyleRiderRig>()).BuildBrakeStop();
                var clips = AssetDatabase.FindAssets("t:AnimationClip", new[] { Clips })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(guid)))
                    .ToDictionary(clip => clip.name);
                SetupController(clips);
                AssetDatabase.SaveAssets();
                Debug.Log("BRAKE_STOP_REBUILT");
            }
            finally { Object.DestroyImmediate(model); }
        }

        [MenuItem("SnowGame/Art/Rebuild Riding Posture")]
        public static void RebuildRidingPosture()
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                new Baker(model, model.GetComponent<FreestyleRiderRig>()).BuildRidingPosture();
                AssetDatabase.SaveAssets();
                Debug.Log("RIDING_POSTURE_REBUILT");
            }
            finally { Object.DestroyImmediate(model); }
        }

        static void SaveMirroredMesh(Mesh source)
        {
            var reflection = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            var mesh = Object.Instantiate(source);
            mesh.name = "FreestyleRiderRightFoot";
            mesh.vertices = source.vertices.Select(reflection.MultiplyPoint3x4).ToArray();
            mesh.normals = source.normals.Select(reflection.MultiplyVector).ToArray();
            mesh.tangents = source.tangents.Select(t => new Vector4(-t.x, t.y, t.z, -t.w)).ToArray();
            mesh.bindposes = source.bindposes.Select(matrix => reflection * matrix * reflection).ToArray();
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                int[] indices = source.GetIndices(submesh);
                for (int i = 0; i < indices.Length; i += 3)
                    (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
                mesh.SetTriangles(indices, submesh);
            }
            mesh.RecalculateBounds();
            var previous = AssetDatabase.LoadAssetAtPath<Mesh>(MirrorPath);
            if (previous)
            {
                EditorUtility.CopySerialized(mesh, previous);
                EditorUtility.SetDirty(previous);
                Object.DestroyImmediate(mesh);
            }
            else AssetDatabase.CreateAsset(mesh, MirrorPath);
        }

        static Material RiderMaterial(Material source)
        {
            string path = Folder + "/" + source.name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = source.name };
                material.SetColor("_BaseColor", source.color);
                material.SetTexture("_BaseMap", source.mainTexture);
                material.SetFloat("_Smoothness", .25f);
                AssetDatabase.CreateAsset(material, path);
            }
            if (source.name == "Rider_Albedo" && !material.GetTexture("_BaseMap"))
            {
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Rider_BaseColor.png"));
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        static AnimatorController SetupController(Dictionary<string, AnimationClip> clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            if (controller.layers.Length == 0) controller.AddLayer("Base Layer");
            var machine = controller.layers[0].stateMachine;
            if (!controller.parameters.Any(p => p.name == "Steer"))
            {
                controller.AddParameter("Steer", AnimatorControllerParameterType.Float);
                controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            }
            var ride = State(machine, "Ride");
            var speed = ride.motion as BlendTree;
            if (!speed) speed = Tree(controller, "Ride speed", "Speed");
            var steering = speed.children.Select(c => c.motion as BlendTree).ToArray();
            speed.children = new ChildMotion[0];
            for (int i = 0; i < 2; i++)
            {
                var tree = i < steering.Length && steering[i] ? steering[i] : Tree(controller, i == 0 ? "Cruise" : "Fast", "Steer");
                tree.children = new ChildMotion[0];
                tree.AddChild(clips[Turns[0]], -1);
                tree.AddChild(clips[Turns[1]], -.55f);
                tree.AddChild(clips[Turns[2]], -.21f);
                tree.AddChild(clips[i == 0 ? Glide : "GlideFast"], 0);
                tree.AddChild(clips[Turns[3]], .21f);
                tree.AddChild(clips[Turns[4]], .55f);
                tree.AddChild(clips[Turns[5]], 1);
                speed.AddChild(tree, i);
                EditorUtility.SetDirty(tree);
            }
            ride.motion = speed;
            machine.defaultState = ride;
            foreach (string name in Actions)
                State(machine, name).motion = clips[name];
            if (!controller.parameters.Any(p => p.name == "BrakeSpeed"))
                controller.AddParameter("BrakeSpeed", AnimatorControllerParameterType.Float);
            var brake = State(machine, "Brake");
            var braking = brake.motion as BlendTree;
            if (!braking) braking = Tree(controller, "Braking pressure", "BrakeSpeed");
            braking.children = new ChildMotion[0];
            braking.AddChild(clips["BrakeStop"], 0f);
            braking.AddChild(clips["BrakeHold"], 1f);
            brake.motion = braking;
            EditorUtility.SetDirty(braking);
            EditorUtility.SetDirty(speed);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        static AnimatorState State(AnimatorStateMachine machine, string name)
        {
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name) ?? machine.AddState(name);
            EditorUtility.SetDirty(state);
            return state;
        }

        static BlendTree Tree(AnimatorController owner, string name, string parameter)
        {
            var tree = new BlendTree { name = name, blendType = BlendTreeType.Simple1D, blendParameter = parameter, useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, owner);
            return tree;
        }

        internal sealed class BoardGeometry
        {
            readonly Transform[] bones;
            readonly Matrix4x4[] bindPoses;
            readonly Vector3[] vertices;
            readonly BoneWeight[] weights;
            readonly int[] triangles;

            public BoardGeometry(SkinnedMeshRenderer skin)
            {
                var mesh = skin.sharedMesh;
                int board = Array.FindIndex(skin.sharedMaterials, material => material.name.Contains("Board"));
                if (board < 0) throw new InvalidOperationException("The Rider FBX has no snowboard submesh.");
                int[] sourceTriangles = mesh.GetIndices(board);
                int[] indices = sourceTriangles.Distinct().ToArray();
                var localIndices = indices.Select((index, i) => (index, i)).ToDictionary(pair => pair.index, pair => pair.i);
                triangles = sourceTriangles.Select(index => localIndices[index]).ToArray();
                var positions = mesh.vertices;
                var boneWeights = mesh.boneWeights;
                vertices = indices.Select(i => positions[i]).ToArray();
                weights = indices.Select(i => boneWeights[i]).ToArray();
                bones = skin.bones;
                bindPoses = mesh.bindposes;
            }

            public Vector3[] Points()
            {
                var matrices = bones.Select((bone, i) => bone.localToWorldMatrix * bindPoses[i]).ToArray();
                return vertices.Select((vertex, i) =>
                {
                    var weight = weights[i];
                    return matrices[weight.boneIndex0].MultiplyPoint3x4(vertex) * weight.weight0
                        + matrices[weight.boneIndex1].MultiplyPoint3x4(vertex) * weight.weight1
                        + matrices[weight.boneIndex2].MultiplyPoint3x4(vertex) * weight.weight2
                        + matrices[weight.boneIndex3].MultiplyPoint3x4(vertex) * weight.weight3;
                }).ToArray();
            }

            public Vector3 ClosestPoint(Vector3 point)
            {
                var points = Points();
                Vector3 closest = points[0];
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = points[triangles[i]];
                    var b = points[triangles[i + 1]];
                    var c = points[triangles[i + 2]];
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    var projected = point - normal * Vector3.Dot(point - a, normal);
                    if (Vector3.Dot(Vector3.Cross(b - a, projected - a), normal) >= 0 &&
                        Vector3.Dot(Vector3.Cross(c - b, projected - b), normal) >= 0 &&
                        Vector3.Dot(Vector3.Cross(a - c, projected - c), normal) >= 0 &&
                        normal.sqrMagnitude > .5f)
                        Consider(projected);
                    else
                    {
                        ConsiderEdge(a, b);
                        ConsiderEdge(b, c);
                        ConsiderEdge(c, a);
                    }
                }
                return closest;

                void Consider(Vector3 candidate)
                {
                    if ((candidate - point).sqrMagnitude < (closest - point).sqrMagnitude)
                        closest = candidate;
                }
                void ConsiderEdge(Vector3 start, Vector3 end)
                {
                    var edge = end - start;
                    float along = Vector3.Dot(point - start, edge) / Mathf.Max(edge.sqrMagnitude, .000001f);
                    Consider(start + edge * Mathf.Clamp01(along));
                }
            }
        }

        sealed class Baker
        {
            readonly GameObject model;
            readonly FreestyleRiderRig rig;
            readonly Transform[] nodes;
            readonly string[] paths;
            readonly Dictionary<string, AnimationClip> sources = new Dictionary<string, AnimationClip>();
            readonly Dictionary<string, AnimationClip> output = new Dictionary<string, AnimationClip>();
            readonly Pose rest;
            readonly BoardGeometry board;
            readonly Vector3 boardCenter;
            readonly Transform hand, upperArm, forearm;
            readonly Vector3 boardXAxis, boardZAxis;

            public Baker(GameObject model, FreestyleRiderRig rig)
            {
                this.model = model;
                this.rig = rig;
                nodes = model.GetComponentsInChildren<Transform>().Where(t => t != model.transform).ToArray();
                paths = nodes.Select(t => AnimationUtility.CalculateTransformPath(t, model.transform)).ToArray();
                rest = Read();
                rig.Hips = Bone("Bip001");
                rig.Spine = Bone("Bip001 Spine1");
                rig.Board = Bone("Dummy001");
                rig.LeftThigh = Bone("Bip001 L Thigh"); rig.LeftCalf = Bone("Bip001 L Calf"); rig.LeftFoot = Bone("Bip001 L Foot");
                rig.RightThigh = Bone("Bip001 R Thigh"); rig.RightCalf = Bone("Bip001 R Calf"); rig.RightFoot = Bone("Bip001 R Foot");
                hand = Bone("Bip001 R Hand");
                upperArm = Bone("Bip001 R UpperArm"); forearm = Bone("Bip001 R Forearm");
                board = new BoardGeometry(model.GetComponentInChildren<SkinnedMeshRenderer>());

                Sample(Glide, 0);
                var vertices = board.Points();
                var bounds = new Bounds(vertices[0], Vector3.zero);
                foreach (var vertex in vertices) bounds.Encapsulate(vertex);
                boardCenter = rig.Board.InverseTransformPoint(bounds.center);
                boardXAxis = rig.Board.InverseTransformVector(Vector3.right);
                boardZAxis = rig.Board.InverseTransformVector(Vector3.forward);
            }

            Transform Bone(string name) => Array.Find(nodes, node => node.name == name)
                ?? throw new InvalidOperationException("Missing Rider bone " + name);

            public Dictionary<string, AnimationClip> Build()
            {
                GroundLoop(Glide);
                GroundLoop("GlideFast");
                foreach (var turn in Turns) GroundLoop(turn);
                Bake(Charge, .75f, false, t =>
                {
                    Sample(Charge, Mathf.Min(9f, t * 28f));
                    GroundBoard();
                });

                Sample(Glide, 0);
                GroundBoard();
                Pose glide = Read();
                Sample("Stumble", 0);
                GroundBoard();
                Pose impact = Read();
                Sample(Air, 0);
                SetBoardCenter(new Vector3(0, .16f, 0));
                Pose air = Read();
                Sample("MethodEnter", 5);
                SetBoardCenter(new Vector3(0, .18f, 0));
                FixGrip();
                Pose grab = Read();

                Bake("Takeoff", .16f, false, t =>
                {
                    Sample("Takeoff", Mathf.Lerp(0, 4, t));
                    SetBoardCenter(new Vector3(0, Mathf.SmoothStep(.022f, .18f, t), 0));
                    ApplyBlend(Read(), air, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, 1, t)));
                });
                Bake(Air, .8f, true, t =>
                {
                    Apply(air);
                    float lift = (1 - Mathf.Cos(2 * Mathf.PI * t)) * .5f;
                    rig.Hips.position += Vector3.up * (.055f * lift);
                    rig.Hips.rotation = Quaternion.AngleAxis(-6f * lift, Vector3.right) * rig.Hips.rotation;
                });
                Bake("MethodEnter", .18f, false, t =>
                {
                    ApplyBlend(air, grab, Mathf.SmoothStep(0, 1, t));
                });
                Bake("MethodHold", .55f, true, t =>
                {
                    Apply(grab);
                    float accent = Mathf.Sin(2 * Mathf.PI * t) * 2f;
                    rig.Hips.rotation = Quaternion.AngleAxis(accent, Vector3.forward) * rig.Hips.rotation;
                });
                Bake("MethodRelease", .17f, false, t => ApplyBlend(grab, air, Mathf.SmoothStep(0, 1, t)));

                Bake("Land", .38f, false, t =>
                {
                    Sample("Land", Mathf.Lerp(3, 19, t));
                    GroundBoard();
                });
                Bake("Stumble", .52f, false, t =>
                {
                    ApplyBlend(impact, glide, Mathf.SmoothStep(0, 1, t));
                    float sway = Mathf.Sin(2 * Mathf.PI * t) * (1f - t);
                    rig.Spine.rotation = Quaternion.AngleAxis(sway * 42f, Vector3.forward) * rig.Spine.rotation;
                    upperArm.rotation = Quaternion.AngleAxis(sway * -45f, Vector3.forward) * upperArm.rotation;
                    var leftArm = Bone("Bip001 L UpperArm");
                    leftArm.rotation = Quaternion.AngleAxis(sway * -38f, Vector3.forward) * leftArm.rotation;
                    GroundBoard();
                });
                Bake("Fall", .68f, false, t =>
                {
                    Sample("Stumble", Mathf.Lerp(0, 26, Mathf.Min(1, t / .87f)));
                    if (t > .87f)
                    {
                        Pose recovery = Read();
                        Sample("Fall", 0);
                        ApplyBlend(recovery, Read(), Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.87f, 1, t)));
                    }
                    // The source tumble travels over a metre. Keep it close to the
                    // frozen rider before the checkpoint respawn.
                    rig.Hips.position = new Vector3(rig.Hips.position.x, rig.Hips.position.y, rig.Hips.position.z * .52f);
                });
                BuildGroundSwitch();
                BuildBrakeStop();
                return output;
            }

            public void BuildBrakeStop()
            {
                Pose glide = ReadClip(Glide, 0f);
                Transform leftArm = Bone("Bip001 L UpperArm");
                Transform rightArm = Bone("Bip001 R UpperArm");
                // Turn the whole bound pose around the board, keeping both boots attached.
                // The existing stance reflection supplies the opposite-foot version.
                void PoseBrake(float turn, float pressure, float breath)
                {
                    Apply(glide);
                    rig.Compress(pressure + breath);
                    Vector3 pivot = rig.Board.TransformPoint(boardCenter);
                    rig.Hips.RotateAround(pivot, Vector3.up, -72f * turn);
                    rig.Hips.RotateAround(pivot, Vector3.right, -9f * turn);
                    rig.Spine.rotation = Quaternion.AngleAxis(24f * turn, Vector3.up) * rig.Spine.rotation;
                    leftArm.rotation = Quaternion.AngleAxis(-17f * turn, Vector3.forward) * leftArm.rotation;
                    rightArm.rotation = Quaternion.AngleAxis(17f * turn, Vector3.forward) * rightArm.rotation;
                    GroundBoard();
                }
                Bake("BrakeEnter", RiderAnimationBridge.BrakeEnterDuration, false, t =>
                    PoseBrake(Ease(.12f, 1f, t), .085f * Ease(0f, .7f, t), 0f));
                Bake("BrakeHold", 1.6f, true, t =>
                    PoseBrake(1f, .085f, .003f * (1f - Mathf.Cos(t * 2f * Mathf.PI))));
                Bake("BrakeStop", 2f, true, t =>
                    PoseBrake(1f, .035f, .002f * (1f - Mathf.Cos(t * 2f * Mathf.PI))));
            }

            public void BuildGroundSwitch()
            {
                Pose glide = ReadClip(Glide, 0f);
                Transform leftArm = Bone("Bip001 L UpperArm");
                Transform rightArm = Bone("Bip001 R UpperArm");
                Bake("GroundSwitch", TrickController.GroundSwitchDuration, false, t =>
                {
                    float seconds = t * TrickController.GroundSwitchDuration;
                    float windup = TrickController.GroundSwitchWindup;
                    float turnEnd = TrickController.GroundSwitchTurnEnd;
                    float recover = TrickController.GroundSwitchRecoveryStart;
                    Apply(glide);
                    float compression = seconds < windup ? .075f * Ease(0f, windup, seconds)
                        : seconds < .42f ? .075f * (1f - Ease(windup, .42f, seconds))
                        : seconds < turnEnd ? 0f
                        : seconds < recover ? .045f * Ease(turnEnd, recover, seconds)
                        : .045f * (1f - Ease(recover, TrickController.GroundSwitchDuration, seconds));
                    rig.Compress(compression);
                    float balance = Ease(windup, .46f, seconds) * (1f - Ease(turnEnd + .08f, TrickController.GroundSwitchDuration, seconds));
                    leftArm.rotation = Quaternion.AngleAxis(-12f * balance, Vector3.forward) * leftArm.rotation;
                    rightArm.rotation = Quaternion.AngleAxis(12f * balance, Vector3.forward) * rightArm.rotation;
                    GroundBoard();
                    // A small unweighting of the board, followed by a single soft absorption.
                    float lift = .045f * Ease(windup, .42f, seconds) * (1f - Ease(turnEnd - .12f, turnEnd + .06f, seconds));
                    rig.Hips.position += Vector3.up * lift;
                });
            }

            static float Ease(float start, float end, float time) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, time));

            Pose ReadClip(string name, float time)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Clips + "/" + name + ".anim");
                Apply(rest);
                clip.SampleAnimation(model, time);
                return Read();
            }

            public void BuildRidingPosture()
            {
                GroundLoop(Glide);
                GroundLoop("GlideFast");
                foreach (var turn in Turns) GroundLoop(turn);
                BuildGroundSwitch();
                BuildBrakeStop();
            }

            void RaiseRidingPose(float lift)
            {
                Vector3 left = rig.LeftFoot.position, right = rig.RightFoot.position;
                Quaternion leftRotation = rig.LeftFoot.rotation, rightRotation = rig.RightFoot.rotation;
                Vector3 boardPosition = rig.Board.position;
                Quaternion boardRotation = rig.Board.rotation;
                // Keep some knee bend and never stretch a leg or move either binding.
                float Room(Transform thigh, Transform calf, Transform foot)
                {
                    float reach = (Vector3.Distance(thigh.position, calf.position)
                        + Vector3.Distance(calf.position, foot.position)) * .95f;
                    Vector3 offset = thigh.position - foot.position;
                    return Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, reach * reach
                        - Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude)) - offset.y);
                }
                lift = Mathf.Min(lift, Room(rig.LeftThigh, rig.LeftCalf, rig.LeftFoot),
                    Room(rig.RightThigh, rig.RightCalf, rig.RightFoot));
                rig.Hips.position += Vector3.up * lift;
                Vector3 torso = Bone("Bip001 Neck").position - rig.Spine.position;
                rig.Spine.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(torso, Vector3.up), .3f) * rig.Spine.rotation;
                FreestyleRiderRig.Reach(rig.LeftThigh, rig.LeftCalf, rig.LeftFoot, left);
                FreestyleRiderRig.Reach(rig.RightThigh, rig.RightCalf, rig.RightFoot, right);
                rig.LeftFoot.rotation = leftRotation;
                rig.RightFoot.rotation = rightRotation;
                rig.Board.SetPositionAndRotation(boardPosition, boardRotation);
            }

            void GroundLoop(string name)
            {
                bool fast = name == "GlideFast";
                Bake(name, 1.333333f, true, t =>
                {
                    Sample(fast ? Glide : name, t * 40f);
                    float lift = name == Glide || fast ? .12f
                        : name.EndsWith("_Light", StringComparison.Ordinal) ? .075f
                        : name.EndsWith("_Medium", StringComparison.Ordinal) ? .035f : 0f;
                    if (lift > 0f) RaiseRidingPose(lift);
                    if (fast)
                    {
                        float breath = (1 - Mathf.Cos(2f * Mathf.PI * t)) * .5f;
                        rig.Compress(.012f + breath * .006f);
                        Vector3 toeDirection = rig.RightFoot.TransformDirection(new Vector3(0f, .99559f, .09386f));
                        rig.Spine.rotation = Quaternion.AngleAxis(4f, Vector3.Cross(Vector3.up, toeDirection)) * rig.Spine.rotation;
                        rig.Board.Rotate(Vector3.forward, Mathf.Sin(t * 16f * Mathf.PI) * .65f, Space.World);
                    }
                    else if (name.EndsWith("_Heavy", StringComparison.Ordinal))
                    {
                        rig.Compress(.04f);
                        float bank = name.StartsWith("Left", StringComparison.Ordinal) ? 48f : -8f;
                        rig.Spine.rotation = Quaternion.AngleAxis(bank, Vector3.forward) * rig.Spine.rotation;
                    }
                    if (name.Contains("_Carve_"))
                    {
                        float sign = name.StartsWith("Left", StringComparison.Ordinal) ? 1f : -1f;
                        float angle = name.EndsWith("_Heavy", StringComparison.Ordinal) ? 13f
                            : name.EndsWith("_Medium", StringComparison.Ordinal) ? 7f : 3f;
                        rig.Hips.RotateAround(rig.Board.TransformPoint(boardCenter), Vector3.forward, sign * angle);
                    }
                    GroundBoard();
                });
            }

            void FixGrip()
            {
                var finger = Bone("Bip001 R Finger0");
                Vector3 offset = rig.Board.InverseTransformPoint(hand.position) - boardCenter;
                Vector3 across = boardXAxis.normalized;
                Vector3 along = boardZAxis.normalized;
                float side = Mathf.Sign(Vector3.Dot(offset, across));
                float length = Mathf.Clamp(Vector3.Dot(offset, along) / boardZAxis.magnitude, -.46f, .46f);
                Vector3 edge = board.ClosestPoint(rig.Board.TransformPoint(boardCenter + boardXAxis * (side * .22f) + boardZAxis * length));
                float reach = Vector3.Distance(upperArm.position, forearm.position) + Vector3.Distance(forearm.position, hand.position);
                float gloveLength = Vector3.Distance(finger.position, hand.position) * .43f;
                if (Vector3.Distance(upperArm.position, edge) > reach + gloveLength - .015f)
                {
                    Quaternion tuck = Quaternion.FromToRotation(upperArm.position - rig.Spine.position, edge - rig.Spine.position);
                    rig.Spine.rotation = Quaternion.RotateTowards(Quaternion.identity, tuck, 35f) * rig.Spine.rotation;
                }
                Vector3 wrist = edge + (upperArm.position - edge).normalized * gloveLength;
                FreestyleRiderRig.Reach(upperArm, forearm, hand, wrist);
                hand.rotation = Quaternion.FromToRotation(finger.position - hand.position, edge - hand.position) * hand.rotation;
            }

            void GroundBoard() => rig.Hips.position += Vector3.up * (-.018f - board.Points().Min(v => v.y));
            void SetBoardCenter(Vector3 center) => rig.Hips.position += center - rig.Board.TransformPoint(boardCenter);

            void Sample(string name, float frame)
            {
                if (!sources.TryGetValue(name, out var clip))
                {
                    clip = AssetDatabase.LoadAllAssetsAtPath(Folder + "/Ride@" + name + ".FBX").OfType<AnimationClip>()
                        .Single(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
                    sources.Add(name, clip);
                }
                Apply(rest);
                clip.SampleAnimation(model, Mathf.Min(clip.length, frame / clip.frameRate));
            }

            Pose Read() => new Pose(nodes.Select(n => n.localPosition).ToArray(), nodes.Select(n => n.localRotation).ToArray(),
                nodes.Select(n => n.localScale).ToArray());

            void Apply(Pose pose) => ApplyBlend(pose, pose, 0f);

            void ApplyBlend(Pose a, Pose b, float weight)
            {
                for (int i = 0; i < nodes.Length; i++)
                {
                    nodes[i].localPosition = Vector3.Lerp(a.Position[i], b.Position[i], weight);
                    nodes[i].localRotation = Quaternion.Slerp(a.Rotation[i], b.Rotation[i], weight);
                    nodes[i].localScale = Vector3.Lerp(a.Scale[i], b.Scale[i], weight);
                }
            }

            void Bake(string name, float duration, bool loop, Action<float> sample)
            {
                var clip = new AnimationClip { name = name, frameRate = 60 };
                int steps = Mathf.CeilToInt(duration * clip.frameRate);
                var poses = new Pose[steps + 1];
                for (int frame = 0; frame <= steps; frame++)
                {
                    if (loop && frame == steps) poses[frame] = poses[0];
                    else { sample((float)frame / steps); poses[frame] = Read(); }
                }
                for (int i = 0; i < nodes.Length; i++)
                {
                    int node = i;
                    Vector3Curve("m_LocalPosition", pose => pose.Position[node]);
                    for (int c = 0; c < 4; c++)
                    {
                        int axis = c;
                        Curve("m_LocalRotation." + "xyzw"[axis], pose => pose.Rotation[node][axis]);
                    }
                    Vector3Curve("m_LocalScale", pose => pose.Scale[node]);

                    void Vector3Curve(string property, Func<Pose, Vector3> value)
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            int axis = c;
                            Curve(property + "." + "xyz"[axis], pose => value(pose)[axis]);
                        }
                    }
                    void Curve(string property, Func<Pose, float> value)
                    {
                        var keys = new Keyframe[steps + 1];
                        for (int frame = 0; frame <= steps; frame++)
                            keys[frame] = new Keyframe(duration * frame / steps, value(poses[frame]));
                        if (keys.All(key => Mathf.Abs(key.value - keys[0].value) < .00001f))
                            keys = new[] { keys[0], keys[steps] };
                        clip.SetCurve(paths[node], typeof(Transform), property, new AnimationCurve(keys));
                    }
                }
                clip.EnsureQuaternionContinuity();
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = loop;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                string path = Clips + "/" + name + ".anim";
                var previous = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (previous)
                {
                    EditorUtility.CopySerialized(clip, previous);
                    EditorUtility.SetDirty(previous);
                    Object.DestroyImmediate(clip);
                    clip = previous;
                }
                else AssetDatabase.CreateAsset(clip, path);
                output.Add(name, clip);
            }

            sealed class Pose
            {
                public readonly Vector3[] Position, Scale;
                public readonly Quaternion[] Rotation;
                public Pose(Vector3[] position, Quaternion[] rotation, Vector3[] scale)
                { Position = position; Rotation = rotation; Scale = scale; }
            }
        }
    }
}



