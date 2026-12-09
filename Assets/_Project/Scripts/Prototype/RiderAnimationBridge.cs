using System.Collections.Generic;
using UnityEngine;

namespace SnowGame.Prototype
{
    // Gameplay supplies travel, slope alignment and trick rotation.
    [DefaultExecutionOrder(150)]
    public sealed class RiderAnimationBridge : MonoBehaviour
    {
        public const float BrakeEnterDuration = .42f;
        public SnowboardMotor Motor;
        public PrototypeInput Input;
        public TrickController Skills;
        Animator animator;
        string state;
        bool wasGrounded;
        float landingUntil;
        FreestyleRiderRig rig;
        bool wasRunning;
        SkinnedMeshRenderer ridingSkin;
        readonly Dictionary<AirTrick, AirTrickModel> trickModels = new Dictionary<AirTrick, AirTrickModel>();
        AirTrickModel visibleTrick;
        float returnStarted = float.NegativeInfinity;
        const float ReturnDuration = .22f;
        bool methodStarted;
        bool playedAirbornePose;
        int jumps, landings;
        float stateUntil;
        float airborneSince = -1f;
        float chargeVelocity;
        float carveBlend;
        float carveBlendVelocity;
        static readonly int Ground = Animator.StringToHash("Base Layer.Ride");
        static readonly int Steer = Animator.StringToHash("Steer");
        static readonly int Speed = Animator.StringToHash("Speed");
        static readonly int BrakeSpeed = Animator.StringToHash("BrakeSpeed");

        void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            if (animator) { animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
            if (animator && animator.HasState(0, Ground)) rig = animator.GetComponent<FreestyleRiderRig>();
        }

        void Start()
        {
            if (Motor) Motor.UsesFreestyleRig = rig != null;
            if (rig) ridingSkin = GetComponentInChildren<SkinnedMeshRenderer>();
        }

        AirTrickModel GetTrickModel(AirTrick trick)
        {
            if (trickModels.TryGetValue(trick, out var model)) return model;
            var definition = AirTrickLibrary.Find(trick);
            var resource = Resources.Load<GameObject>("AirTricks/" + definition.Model);
            if (resource && resource.GetComponent<Animation>()?.clip)
                model = new AirTrickModel(resource, transform.parent, ridingSkin);
            else Debug.LogError("Missing legacy animation for " + definition.Name);
            trickModels.Add(trick, model);
            return model;
        }

        void Update()
        {
            if (!animator || !Motor) return;
            if (rig)
            {
                UpdateFreestyle();

                return;
            }
            if (Motor.Grounded && !wasGrounded) landingUntil = Time.time + .18f;
            wasGrounded = Motor.Grounded;
            string next = Skills && Skills.Holding ? (Motor.Freestyle ? "MethodAir" : "Grab")
                : Skills && Skills.Active && Skills.Trick == AirTrick.Spin180 && !Motor.Grounded
                    ? (Skills.SpinDirection < 0 ? "Spin180Left" : "Spin180Right")
                : !Motor.Grounded ? "Air"
                : Time.time < landingUntil ? "Land" : Input.Brake ? "Brake"
                : Motor.Freestyle && Motor.ChargeSeconds > .05f ? "Crouch"
                : Motor.Freestyle && Motor.CarveLevel != "STRAIGHT" ? CarveState()
                : "Glide";
            if (!Motor.Running) next = "Glide";
            if (!animator.HasState(0, Animator.StringToHash(next))) next = next == "MethodAir" ? "Grab" : next.StartsWith("Spin180") ? "Air" : "Glide";
            bool spinning = next.StartsWith("Spin180");
            animator.speed = spinning ? 1f / Mathf.Max(.1f, Skills.Settings.spinDuration) : 1f;
            if (state == next) return;
            state = next;
            animator.CrossFadeInFixedTime(next, spinning ? .06f : .12f);
        }

        // The authored FBXs carry a mitten blend shape absent from the regular riding mesh.
        // Sample their bound mesh and skeleton together under the motor-controlled visual.
        sealed class AirTrickModel
        {
            readonly Transform mount, board, leftFoot, rightFoot;
            readonly GameObject model;
            readonly AnimationClip clip;
            readonly SkinnedMeshRenderer skin, riding;
            readonly Transform[] bones, targets;
            readonly int[] targetIndices, order;
            readonly Matrix4x4[] bindToSource;
            readonly Vector3[] fromPositions, fromScales;
            readonly Quaternion[] fromRotations;
            public AirTrickModel(GameObject resource, Transform parent, SkinnedMeshRenderer ridingSkin)
            {
                mount = new GameObject(resource.name + " pose").transform;
                mount.SetParent(parent, false);
                model = Instantiate(resource, mount, false);
                var animation = model.GetComponent<Animation>();
                clip = animation.clip;
                animation.enabled = false;
                skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
                riding = ridingSkin;
                bones = skin.bones;
                targets = riding.bones;
                targetIndices = new int[bones.Length];
                order = new int[bones.Length];
                bindToSource = new Matrix4x4[bones.Length];
                fromPositions = new Vector3[bones.Length];
                fromRotations = new Quaternion[bones.Length];
                fromScales = new Vector3[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    targetIndices[i] = System.Array.FindIndex(targets, bone => bone.name == bones[i].name);
                    order[i] = i;
                }
                System.Array.Sort(order, (a, b) => Depth(bones[a]).CompareTo(Depth(bones[b])));
                skin.sharedMaterials = ridingSkin.sharedMaterials;
                skin.updateWhenOffscreen = true;
                board = System.Array.Find(skin.bones, b => b.name == "Dummy001");
                leftFoot = System.Array.Find(skin.bones, b => b.name == "Bip001 L Foot");
                rightFoot = System.Array.Find(skin.bones, b => b.name == "Bip001 R Foot");
                Hide();
            }

            public void Show(FreestyleRiderRig rider)
            {
                mount.gameObject.SetActive(true);
                mount.localPosition = Vector3.zero;
                mount.localRotation = Quaternion.identity;
                mount.localScale = new Vector3(rider.MirrorRequested ? -1f : 1f, 1f, 1f);
                Sample(0);
                Vector3 up = mount.parent.up;
                float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(leftFoot.position - rightFoot.position, up),
                    Vector3.ProjectOnPlane(rider.LeftFoot.position - rider.RightFoot.position, up), up);
                mount.localRotation = Quaternion.AngleAxis(yaw, Vector3.up);
                mount.position += rider.Board.position - board.position;
            }

            public void Sample(float time) => clip.SampleAnimation(model, Mathf.Clamp(time, 0f, clip.length));
            public void SampleNormalized(float progress) => Sample(Mathf.Clamp01(progress) * clip.length);
            static int Depth(Transform bone)
            {
                int depth = 0;
                while (bone.parent) { depth++; bone = bone.parent; }
                return depth;
            }

            // FBX import can change mesh coordinates and bone axes. Establish a common
            // bind space from anatomical landmarks, including the right-foot reflection.
            static Matrix4x4 BindFrame(Transform[] parts, Matrix4x4[] bind)
            {
                Vector3 Joint(string name) => bind[System.Array.FindIndex(parts, b => b.name == "Bip001 " + name)].inverse.GetColumn(3);
                Vector3 left = Joint("L Foot"), right = Joint("R Foot");
                Vector3 origin = (left + right) * .5f;
                Vector3 x = (left - right).normalized;
                Vector3 up = Vector3.ProjectOnPlane(Joint("Head") - origin, x).normalized;
                Vector3 z = Vector3.Cross(x, up);
                float side = Mathf.Sign(Vector3.Dot(z, Joint("L Calf") - left));
                float width = Vector3.Distance(left, right);
                return Matrix4x4.TRS(origin, Quaternion.LookRotation(z, up), new Vector3(width, width, side * width));
            }

            public void StartReturn()
            {
                returnGrip = skin.sharedMesh.blendShapeCount > 0 ? skin.GetBlendShapeWeight(0) : 0f;
                var sourceBind = skin.sharedMesh.bindposes;
                var targetBind = riding.sharedMesh.bindposes;
                var map = BindFrame(targets, targetBind) * BindFrame(bones, sourceBind).inverse;
                for (int i = 0; i < bones.Length; i++)
                {
                    var pose = mount.worldToLocalMatrix * bones[i].localToWorldMatrix;
                    fromPositions[i] = pose.GetColumn(3);
                    fromRotations[i] = pose.rotation;
                    fromScales[i] = pose.lossyScale;
                    bindToSource[i] = targetBind[targetIndices[i]] * map * sourceBind[i].inverse;
                }
            }

            public void BlendToRider(float t)
            {
                // Sample the live Air/Land pose after the riding rig's LateUpdate.
                // Keep rendering the same mesh until both skeletons agree.
                foreach (int i in order)
                {
                    var target = mount.worldToLocalMatrix * targets[targetIndices[i]].localToWorldMatrix * bindToSource[i];
                    var pose = Matrix4x4.TRS(Vector3.Lerp(fromPositions[i], target.GetColumn(3), t),
                        Quaternion.Slerp(fromRotations[i], target.rotation, t),
                        Vector3.Lerp(fromScales[i], target.lossyScale, t));
                    var bone = bones[i];
                    var local = bone.parent.worldToLocalMatrix * mount.localToWorldMatrix * pose;
                    bone.localPosition = local.GetColumn(3);
                    bone.localRotation = local.rotation;
                    bone.localScale = local.lossyScale;
                }
                if (skin.sharedMesh.blendShapeCount > 0) skin.SetBlendShapeWeight(0, (1f - t) * returnGrip);
            }

            float returnGrip;
            public void Hide() => mount.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (rig && Motor && ridingSkin) UpdateTrickModel();
        }

        void UpdateTrickModel()
        {
            AirTrickModel next = null;
            if (Motor.Running && !Motor.Grounded && Skills && Skills.PerformingClip && Skills.ClipTime <= Skills.ClipDuration)
                next = GetTrickModel(Skills.Trick);

            if (visibleTrick != null && next == null && Motor.Running)
            {
                if (float.IsNegativeInfinity(returnStarted))
                {
                    returnStarted = Time.time;
                    visibleTrick.StartReturn();
                }
                float t = Mathf.Clamp01((Time.time - returnStarted) / ReturnDuration);
                visibleTrick.BlendToRider(Mathf.SmoothStep(0, 1, t));
                if (t < 1f) return;
            }
            returnStarted = float.NegativeInfinity;
            if (next != visibleTrick)
            {
                visibleTrick?.Hide();
                ridingSkin.enabled = next == null;
                next?.Show(rig);
                visibleTrick = next;
            }
            if (next == null) return;
            float fractionalTick = Mathf.Clamp(Time.time - Time.fixedTime, 0f, Time.fixedDeltaTime);
            if (Skills.Trick == AirTrick.BackFlip)
            {
                // Move rapidly through the slow initial lift, then follow the remaining
                // reference poses at a steadier pace. The final key still lands at one second.
                float t = Mathf.Clamp01(Skills.ClipTime + fractionalTick);
                float quickStart = (1f - Mathf.Exp(-10f * t)) / (1f - Mathf.Exp(-10f));
                float phase = Mathf.Lerp(t, quickStart, .40f);
                next.Sample(Mathf.Lerp(3f / 18f, 1f, phase));
            }
            else if (Skills.Trick == AirTrick.NoseGrab) next.Sample(Skills.NoseSampleTime(fractionalTick));
            else if (Skills.Trick == AirTrick.IndyAir) next.SampleNormalized(Skills.IndySampleProgress(fractionalTick));
            else next.SampleNormalized((Skills.ClipTime + fractionalTick) / Skills.ClipDuration);
        }

        public void PlayFall()
        {
            if (rig) Play("Fall", .1f, .7f);
        }

        void UpdateFreestyle()
        {
            if (Time.deltaTime <= 0f) return;
            // Start the new stance pose with the turn, rather than after the board has finished.
            rig.MirrorRequested = !Skills || Skills.TargetRightFootForward;
            rig.Motor = Motor;
            bool centering = Skills && Skills.GroundSwitching && !Skills.GroundSwitchRecovering;
            float steer = centering || !Motor.Grounded || Skills && Skills.AligningLanding ? 0f : Input.Steer;
            if (rig.MirrorRequested) steer = -steer;
            // Keep the ride tree moving through intermediate carve poses during a quick reversal.
            carveBlend = Mathf.SmoothDamp(carveBlend, Motor.Running ? steer : 0f, ref carveBlendVelocity, centering ? .11f : .36f);
            animator.SetFloat(Steer, carveBlend);
            rig.CarveInput = rig.MirrorRequested ? -carveBlend : carveBlend;
            float speed = Mathf.InverseLerp(SnowboardMotor.CruiseSpeed, SnowboardMotor.FullThrottleSpeed, Motor.Speed);
            animator.SetFloat(Speed, Motor.Running && !centering ? speed : 0f, centering ? .1f : .6f, Time.deltaTime);
            animator.SetFloat(BrakeSpeed, Mathf.InverseLerp(.15f, 8f, Motor.Speed), .2f, Time.deltaTime);

            bool jumped = Motor.JumpCount != jumps;
            bool landed = Motor.LandingCount != landings;
            jumps = Motor.JumpCount;
            landings = Motor.LandingCount;
            if (Motor.Running && !wasRunning && state == "Fall") Play("Ride", .15f);
            wasRunning = Motor.Running;

            float charge = Motor.Running && Motor.Grounded && Input.JumpHeld && !Input.Brake && !Motor.Stumbling
                ? Mathf.SmoothStep(0f, 1f, Motor.ChargeSeconds / .24f) : 0f;
            rig.ChargeWeight = Mathf.SmoothDamp(rig.ChargeWeight, charge, ref chargeVelocity, .065f);

            if (!Motor.Running)
            {
                airborneSince = -1f;
                playedAirbornePose = false;
                methodStarted = false;
                if (state != "Fall" || Time.time >= stateUntil) Play("Ride", .15f);
                return;
            }
            if (jumped)
            {
                airborneSince = Time.time;
                playedAirbornePose = true;
                methodStarted = false;
                Play("Takeoff", .09f, .16f);
                return;
            }
            if (Skills && Skills.GroundSwitching)
            {
                if (Skills.GroundSwitchRecovering)
                    Play("Ride", .36f);
                else Play("GroundSwitch", .16f);
                return;
            }
            if (Motor.Grounded && Skills && Skills.SettlingStance && state == "GroundSwitch")
            {
                // GroundSwitch already contains its one compression and recovery.
                Play("Ride", .16f);
                return;
            }
            if (Motor.Grounded)
            {
                bool showLanding = landed && (playedAirbornePose || Motor.Stumbling);
                airborneSince = -1f;
                playedAirbornePose = false;
                methodStarted = false;
                if (showLanding) Play(Motor.Stumbling ? "Stumble" : "Land", .085f, Motor.Stumbling ? .52f : .38f, true);
                else if (state == "BrakeEnter" || state == "Brake")
                {
                    // Release can interrupt the entry; holding never replays the preparation.
                    if (!Input.Brake) Play("Ride", .38f);
                    else if (Time.time >= stateUntil) Play("Brake", .22f);
                }
                else if (Time.time >= stateUntil)
                {
                    if (Input.Brake) Play("BrakeEnter", .14f, BrakeEnterDuration);
                    else Play("Ride", .17f);
                }
                return;
            }
            if (airborneSince < 0f) airborneSince = Time.time;
            if (!methodStarted && Skills && Skills.Active && Skills.Trick == AirTrick.Grab)
            {
                if (state == "Takeoff" && Time.time < stateUntil) return;
                playedAirbornePose = true;
                methodStarted = true;
                Play("MethodEnter", .09f, .18f);
                return;
            }
            if (state == "MethodEnter")
            {
                if (Time.time >= stateUntil)
                {
                    if (Skills && Skills.Grabbing) Play("MethodHold", .075f);
                    else Play("MethodRelease", .08f, .17f);
                }
                return;
            }
            if (state == "MethodHold")
            {
                if (!Skills || !Skills.Grabbing) Play("MethodRelease", .08f, .17f);
                return;
            }
            // A brief loss of contact on uneven snow should not interrupt a carve or landing.
            if (Time.time - airborneSince >= .095f && (Time.time >= stateUntil || state == "Land" || state == "Stumble"))
            {
                playedAirbornePose = true;
                Play("Air", .12f);
            }
        }

        void Play(string next, float blend, float duration = 0f, bool restart = false)
        {
            if (state == next && !restart) return;
            state = next;
            stateUntil = Time.time + duration;
            animator.CrossFadeInFixedTime(Animator.StringToHash("Base Layer." + next), blend, 0, 0f);
        }
        string CarveState()
        {
            string strength = Motor.CarveLevel == "MEDIUM" ? "Medium" : Motor.CarveLevel == "HEAVY" ? "Heavy" : "Light";
            // The character faces backward after a 180, so local left/right swap.
            float localSteer = Input.Steer * (Skills && Skills.Switch ? -1f : 1f);
            return "Carve" + strength + (localSteer < 0 ? "Left" : "Right");
        }
    }
}

