using UnityEngine;

namespace SnowGame.Prototype
{
    [DefaultExecutionOrder(100)]
    public sealed class FreestyleRiderRig : MonoBehaviour
    {
        static readonly int RideState = Animator.StringToHash("Base Layer.Ride");
        static readonly int GroundSwitchState = Animator.StringToHash("Base Layer.GroundSwitch");
        static readonly int AirState = Animator.StringToHash("Base Layer.Air");
        static readonly int LandState = Animator.StringToHash("Base Layer.Land");
        static readonly int MethodEnterState = Animator.StringToHash("Base Layer.MethodEnter");
        static readonly int MethodHoldState = Animator.StringToHash("Base Layer.MethodHold");
        static readonly int MethodReleaseState = Animator.StringToHash("Base Layer.MethodRelease");
        // Dummy001's local X is board length and Z is width. Preserve the thickness and the boot anchors.
        static readonly Vector3 BoardScale = new Vector3(1.28f / 1.35f, 1f, .395f / .44f);
        // The boot footprint is centered 3.5 cm toward the toes from the authored board pivot.
        const float BoardCenterOffset = .035f;
        // Toe axes measured from the weighted boot soles in the Rider bind mesh.
        static readonly Vector3 LeftToeAxis = new Vector3(0f, .99393f, -.11005f);
        static readonly Vector3 RightToeAxis = new Vector3(0f, .99559f, .09386f);
        public Transform Hips, Spine, Board;
        public Transform LeftThigh, LeftCalf, LeftFoot, RightThigh, RightCalf, RightFoot;
        public float ChargeWeight { get; set; }
        public float CarveInput { get; set; }
        public bool Mirrored => poseReflected;
        public bool MirrorRequested { get; set; }
        public float UpperBodyYaw { get; set; }
        public SnowboardMotor Motor { get; set; }
        public float StanceYaw { get; private set; }
        public bool BlendingStance => stanceBlend < 1f;
        public float StanceBlendProgress => stanceBlend;

        Animator animator;
        Transform[] bones;
        Vector3[] positions;
        Quaternion[] rotations;
        Transform[] mirroredNodes;
        SkinnedMeshRenderer skin;
        Transform[] skinBones;
        Matrix4x4[] authoredBind, mirroredBind;
        Mesh authoredMesh, mirroredMesh;
        bool poseReflected;
        Quaternion[] rotationsBeforeFacing;
        Vector3[] positionsBeforeFacing;
        bool facingApplied;
        Quaternion authoredRootRotation;
        bool renderedRightFoot = true, hasRenderedPose;
        float stanceBlend = 1f;
        bool synchronizeStanceBlend;
        bool recoveringFromAirTurn;
        float landingRecoveryYaw, landingPoseYawOffset, landingHeadYawOffset;
        float stanceBlendStartYaw;
        float animatedHipHeight, stanceAnimationHeight;
        Matrix4x4[] lastDeformations;
        Vector3[] stanceFromPositions, targetPositions;
        Quaternion[] stanceFromRotations, targetRotations;
        int[] pairedSkinBones, skinBoneOrder;
        bool[] landingUpperBody;
        int leftShoulderSkinIndex, rightShoulderSkinIndex, headSkinIndex;
        Vector3 lastHipPosition, stanceFromHip;
        Vector3 lastShoulderLine, stanceFromShoulderLine;
        Vector3 lastHeadFacing, stanceFromHeadFacing;
        Vector3 leftKneePole, rightKneePole;
        Vector3 lastLeftPole, lastRightPole, stanceLeftPole, stanceRightPole;
        Transform head, neck;
        Transform leftArm, leftForearm, leftHand, rightArm, rightForearm, rightHand;
        Vector3 neutralHeadForward, neutralHeadUp;
        Vector3 HeadForwardAxis => Mirrored
            ? new Vector3(-neutralHeadForward.x, neutralHeadForward.y, neutralHeadForward.z)
            : neutralHeadForward;
        float ShoulderSign => Mirrored ? -1f : 1f;
        Vector3 ShoulderLine => ShoulderSign * (rightArm.position - leftArm.position);
        Vector3 unscaledBoard;
        float snowClearance;
        Vector3 authoredVisualOffset;
        Quaternion chestCorrection = Quaternion.identity;
        float hipCorrection;
        void Awake()
        {
            animator = GetComponent<Animator>();
            if (transform.parent) authoredVisualOffset = transform.parent.localPosition;
            skin = GetComponentInChildren<SkinnedMeshRenderer>();
            authoredMesh = skin.sharedMesh;
            skinBones = skin.bones;
            authoredBind = authoredMesh.bindposes;
            mirroredNodes = GetComponentsInChildren<Transform>();
            bones = Hips.GetComponentsInChildren<Transform>();
            positions = new Vector3[bones.Length];
            rotations = new Quaternion[bones.Length];
            rotationsBeforeFacing = new Quaternion[bones.Length];
            positionsBeforeFacing = new Vector3[bones.Length];
            authoredRootRotation = transform.localRotation;
            head = FindBone("Head");
            neck = FindBone("Neck");
            leftArm = FindBone("L UpperArm"); leftForearm = FindBone("L Forearm"); leftHand = FindBone("L Hand");
            rightArm = FindBone("R UpperArm"); rightForearm = FindBone("R Forearm"); rightHand = FindBone("R Hand");
            neutralHeadForward = head.InverseTransformDirection(transform.parent ? transform.parent.forward : Vector3.forward);
            neutralHeadUp = head.InverseTransformDirection(transform.up);
            int count = skinBones.Length;
            lastDeformations = new Matrix4x4[count];
            stanceFromPositions = new Vector3[count];
            targetPositions = new Vector3[count];
            stanceFromRotations = new Quaternion[count];
            targetRotations = new Quaternion[count];
            pairedSkinBones = new int[count];
            skinBoneOrder = new int[count];
            landingUpperBody = new bool[count];
            leftShoulderSkinIndex = System.Array.IndexOf(skinBones, leftArm);
            rightShoulderSkinIndex = System.Array.IndexOf(skinBones, rightArm);
            headSkinIndex = System.Array.IndexOf(skinBones, head);
            for (int i = 0; i < count; i++)
            {
                var bone = skinBones[i];
                landingUpperBody[i] = bone == Hips || bone == Spine || bone.IsChildOf(Spine);
                string name = skinBones[i].name;
                string pair = name.Contains(" L ") ? name.Replace(" L ", " R ") : name.Replace(" R ", " L ");
                int index = System.Array.FindIndex(skinBones, bone => bone.name == pair);
                pairedSkinBones[i] = index < 0 ? i : index;
                skinBoneOrder[i] = i;
            }
            System.Array.Sort(skinBoneOrder, (a, b) => BoneDepth(skinBones[a]).CompareTo(BoneDepth(skinBones[b])));
            for (int i = 0; i < bones.Length; i++)
            {
                positions[i] = bones[i].localPosition;
                rotations[i] = bones[i].localRotation;
            }
        }

        Transform FindBone(string name) => System.Array.Find(bones, bone => bone.name == "Bip001 " + name);

        void Update()
        {
            // Mecanim may leave constant channels untouched. Restore its authored coordinate system first.
            if (Time.deltaTime > 0f)
            {
                if (facingApplied)
                {
                    Board.localScale = unscaledBoard;
                    for (int i = 0; i < bones.Length; i++)
                    {
                        bones[i].localRotation = rotationsBeforeFacing[i];
                        bones[i].localPosition = positionsBeforeFacing[i];
                    }
                }
                facingApplied = false;
                transform.localRotation = authoredRootRotation;
                SetPoseReflection(false);
            }
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return;
            float blend = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Lerp(.026f, .06f, GroundPoseWeight()));
            // Smooth the authored leg and board together. The board is a child of the rear foot.
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                bone.localPosition = positions[i] = Vector3.Lerp(positions[i], bone.localPosition, blend);
                bone.localRotation = rotations[i] = Quaternion.Slerp(rotations[i], bone.localRotation, blend);
            }
            float drop = ChargeWeight * .16f;
            if (drop > .0001f) Compress(drop);
            AlignBootHeadings();
            // Sample animation lift before reflection, counter-rotation and leg reach correction.
            animatedHipHeight = transform.InverseTransformPoint(Hips.position).y;
            if (MirrorRequested && !mirroredMesh)
            {
                mirroredMesh = Resources.Load<Mesh>("FreestyleRiderRightFoot");
                if (!mirroredMesh) throw new System.InvalidOperationException("Missing mirrored Freestyle Rider mesh.");
                mirroredBind = mirroredMesh.bindposes;
            }
            Mesh mesh = MirrorRequested ? mirroredMesh : authoredMesh;
            if (renderedRightFoot != MirrorRequested)
            {
                if (hasRenderedPose && Motor)
                {
                    // Convert the previous visible pose to the new stance's skin binding.
                    // Left/right anatomical counterparts keep the pose continuous when mirroring.
                    var bind = MirrorRequested ? mirroredBind : authoredBind;
                    for (int i = 0; i < skinBones.Length; i++)
                    {
                        Matrix4x4 pose = lastDeformations[pairedSkinBones[i]] * bind[i].inverse;
                        stanceFromPositions[i] = pose.MultiplyPoint3x4(Vector3.zero);
                        stanceFromRotations[i] = pose.rotation;
                    }
                    stanceBlend = 0f;
                    stanceFromHip = lastHipPosition;
                    stanceFromShoulderLine = lastShoulderLine;
                    stanceFromHeadFacing = lastHeadFacing;
                    stanceLeftPole = lastRightPole;
                    stanceRightPole = lastLeftPole;
                    stanceAnimationHeight = animatedHipHeight;
                    synchronizeStanceBlend = Motor.Skills && Motor.Skills.TurningStance;
                    recoveringFromAirTurn = leftShoulderSkinIndex >= 0 && rightShoulderSkinIndex >= 0 &&
                        Motor.Skills && Motor.Skills.LandingTurnDirection != 0;
                    stanceBlendStartYaw = renderedRightFoot ? 0f : 180f;
                }
                renderedRightFoot = MirrorRequested;
            }
            if (skin.sharedMesh != mesh) skin.sharedMesh = mesh;
            SetPoseReflection(MirrorRequested);
            // Keep the adjustment out of Mecanim and the pose smoothing history.
            for (int i = 0; i < bones.Length; i++)
            {
                rotationsBeforeFacing[i] = bones[i].localRotation;
                positionsBeforeFacing[i] = bones[i].localPosition;
            }
            StanceYaw = renderedRightFoot ? 0f : 180f;
            transform.localRotation = authoredRootRotation * Quaternion.Euler(0f, -StanceYaw, 0f);
            // Counter the rendered turn, including the motor's smoothing, in the same frame.
            bool airSpin = Motor && Motor.Skills && Motor.Skills.AirSpinning;
            if (Motor) UpperBodyYaw = airSpin ? 0f : -Mathf.DeltaAngle(StanceYaw, Motor.VisualTrickYaw);
            // A fresh, animation-derived pole each frame: never feed a corrected knee
            // back into the next solve or swap delayed velocities between anatomical legs.
            leftKneePole = KneePole(LeftThigh, LeftCalf, LeftFoot, LeftToeAxis, stanceLeftPole);
            rightKneePole = KneePole(RightThigh, RightCalf, RightFoot, RightToeAxis, stanceRightPole);
            ApplyUpperBodyFacing();
            ApplyRidingFeedback(airSpin);
            BlendToAuthoredStance();
            ApplyTurnPosture();
            LiftTrailingFoot();

            facingApplied = true;
            if (Motor)
            {
                var bind = MirrorRequested ? mirroredBind : authoredBind;
                for (int i = 0; i < skinBones.Length; i++)
                    lastDeformations[i] = Motor.transform.worldToLocalMatrix * skinBones[i].localToWorldMatrix * bind[i];
                hasRenderedPose = true;
                lastHipPosition = Motor.transform.InverseTransformPoint(Hips.position);
                lastShoulderLine = Motor.transform.InverseTransformDirection(ShoulderLine);
                lastHeadFacing = Motor.transform.InverseTransformDirection(head.TransformDirection(HeadForwardAxis));
                lastLeftPole = Motor.transform.InverseTransformDirection(BendDirection(LeftThigh, LeftCalf, LeftFoot));
                lastRightPole = Motor.transform.InverseTransformDirection(BendDirection(RightThigh, RightCalf, RightFoot));
            }
            ResizeBoard();
            if (Motor && Motor.Game.TimeRide) FitBoardToSnow();
        }

        void FitBoardToSnow()
        {
            var visual = Motor.Visual;
            Quaternion frame = Motor.RenderFrame;
            visual.position = Motor.RenderPosition + frame * authoredVisualOffset;
            Vector3 up = frame * Vector3.up;
            bool fitLoop = Motor.Grounded && Motor.Game.TimeRide.InLoop && (!Motor.Skills || !Motor.Skills.Active);
            float lift = float.NegativeInfinity;
            if (Motor.Grounded)
            {
                if (fitLoop)
                    AlignWithLoopSurface(visual, up);
                // The capsule contacts at its center. Check the rendered board footprint on
                // bank transitions and lips, after animation has placed both boots.
                for (int end = -1; end <= 1; end++)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 basePoint = Board.position + Board.right * (.60f * end) + Board.forward * (.17f * side);
                    if (Physics.Raycast(basePoint + up * .35f, -up, out var hit, .55f, 1 << 8, QueryTriggerInteraction.Ignore))
                        lift = Mathf.Max(lift, .37f - hit.distance);
                }
            }
            if (!Motor.Running) snowClearance = 0f;
            else if (fitLoop && !float.IsNegativeInfinity(lift))
                snowClearance = Mathf.Max(-.12f, lift);
            else
                snowClearance = Mathf.Max(Mathf.Max(0f, lift), snowClearance * Mathf.Exp(-22f * Time.deltaTime));
            visual.position += up * snowClearance;
        }

        void AlignWithLoopSurface(Transform visual, Vector3 up)
        {
            // Both ends rest on a curved surface. A single triangle normal can
            // change abruptly at a seam, especially while riding upside down.
            Vector3 center = Board.position;
            Vector3 halfSpan = Board.right * .60f;
            if (!Physics.Raycast(center + halfSpan + up * .35f, -up, out var nose, .65f, 1 << 8, QueryTriggerInteraction.Ignore)
                || !Physics.Raycast(center - halfSpan + up * .35f, -up, out var tail, .65f, 1 << 8, QueryTriggerInteraction.Ignore))
                return;
            Quaternion tilt = Quaternion.FromToRotation(halfSpan, nose.point - tail.point);
            visual.rotation = tilt * visual.rotation;
            visual.position += center - Board.position;
        }

        static int BoneDepth(Transform bone)
        {
            int depth = 0;
            while (bone.parent) { depth++; bone = bone.parent; }
            return depth;
        }

        static Vector3 BendDirection(Transform thigh, Transform calf, Transform foot) =>
            Vector3.ProjectOnPlane(calf.position - thigh.position, foot.position - thigh.position).normalized;

        Vector3 KneePole(Transform thigh, Transform calf, Transform foot, Vector3 toeAxis, Vector3 sourcePole)
        {
            Vector3 legAxis = (foot.position - thigh.position).normalized;
            Vector3 authored = Vector3.ProjectOnPlane(calf.position - thigh.position, legAxis).normalized;
            Vector3 toe = Vector3.ProjectOnPlane(foot.TransformDirection(toeAxis), legAxis).normalized;
            float turn = Motor ? Mathf.Abs(Mathf.DeltaAngle(StanceYaw, Motor.VisualTrickYaw)) / 180f : 0f;
            float alignment = Mathf.Sin(Mathf.PI * Mathf.Clamp01(turn));
            Vector3 desired = Vector3.Slerp(authored, toe, alignment).normalized;
            if (Motor && synchronizeStanceBlend && stanceBlend < 1f)
            {
                float angle = Mathf.DeltaAngle(stanceBlendStartYaw, Motor.VisualTrickYaw);
                Vector3 source = Motor.transform.TransformDirection(Quaternion.AngleAxis(angle, Vector3.up) * sourcePole);
                float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Abs(angle) / 175f));
                desired = Vector3.Slerp(source, desired, weight).normalized;
            }
            return desired;
        }
        void BlendToAuthoredStance()
        {
            if (stanceBlend >= 1f || !Motor) return;
            Vector3 up = Motor.Visual.up;
            Vector3 travel = Vector3.ProjectOnPlane(Motor.TravelForward, up);
            if (recoveringFromAirTurn && stanceBlend == 0f)
            {
                // The chest's side relative to travel sets the return direction, even when the rider looks over a shoulder.
                Vector3 sourceChest = Vector3.Cross(Motor.transform.TransformDirection(stanceFromShoulderLine), up);
                landingRecoveryYaw = Vector3.SignedAngle(sourceChest, travel, up);

                Vector3 convertedShoulders = ShoulderSign * (stanceFromPositions[rightShoulderSkinIndex] -
                    stanceFromPositions[leftShoulderSkinIndex]);
                Vector3 convertedChest = Vector3.Cross(Motor.transform.TransformDirection(convertedShoulders), up);
                landingPoseYawOffset = Vector3.SignedAngle(convertedChest, sourceChest, up);

                // Match the helmet across the bind swap while keeping the chest in charge of the turn.
                landingHeadYawOffset = 0f;
                if (headSkinIndex >= 0)
                {
                    Quaternion rebasedHead = Quaternion.AngleAxis(landingPoseYawOffset, up) *
                        Motor.transform.rotation * stanceFromRotations[headSkinIndex];
                    Vector3 convertedGaze = Vector3.ProjectOnPlane(rebasedHead * HeadForwardAxis, up);
                    Vector3 savedGaze = Vector3.ProjectOnPlane(Motor.transform.TransformDirection(stanceFromHeadFacing), up);
                    landingHeadYawOffset = Vector3.SignedAngle(convertedGaze, savedGaze, up);
                }
            }
            // Body weight transfer uses the same rendered rotation as the boots and board.
            // The authored pose is reached during the last few degrees, with no second turn phase.
            stanceBlend = synchronizeStanceBlend
                ? Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(stanceBlendStartYaw, Motor.VisualTrickYaw)) / 175f)
                : Mathf.Min(1f, stanceBlend + Time.deltaTime / .3f);
            float weight = Mathf.SmoothStep(0f, 1f, stanceBlend);
            // Keep the clip's windup and push-off moving vertically even while changing stance.
            // Only carry authored vertical motion into the saved pose. Comparing the IK-adjusted
            // target with the previous rendered hips applies the target correction at full weight
            // on the first mirrored frame, bypassing the stance blend and snapping both knees.
            Vector3 sharedLift = synchronizeStanceBlend
                ? Motor.transform.InverseTransformVector(transform.up * (animatedHipHeight - stanceAnimationHeight))
                : Vector3.zero;
            Vector3 left = LeftFoot.position, right = RightFoot.position, boardPosition = Board.position;
            Quaternion leftRotation = LeftFoot.rotation, rightRotation = RightFoot.rotation, boardRotation = Board.rotation;
            Vector3 leftThighOffset = LeftThigh.localPosition, leftCalfOffset = LeftCalf.localPosition, leftFootOffset = LeftFoot.localPosition;
            Vector3 rightThighOffset = RightThigh.localPosition, rightCalfOffset = RightCalf.localPosition, rightFootOffset = RightFoot.localPosition;
            for (int i = 0; i < skinBones.Length; i++)
            {
                targetPositions[i] = skinBones[i].position;
                targetRotations[i] = skinBones[i].rotation;
            }
            // Add the riding pose's shoulder angle without wrapping the recovery to the other side.
            float yaw = recoveringFromAirTurn ? landingRecoveryYaw +
                Vector3.SignedAngle(travel, Vector3.Cross(ShoulderLine, up), up) : 0f;
            Quaternion unwind = Quaternion.AngleAxis(yaw * weight, up);
            Quaternion removeTargetYaw = Quaternion.AngleAxis(-yaw, up);
            Quaternion matchSourceYaw = Quaternion.AngleAxis(landingPoseYawOffset, up);
            Quaternion matchHeadYaw = Quaternion.AngleAxis(landingHeadYawOffset, up);
            Quaternion matchNeckYaw = Quaternion.AngleAxis(landingHeadYawOffset * .5f, up);
            Vector3 fromHip = Motor.transform.TransformPoint(stanceFromHip);
            Vector3 toHip = Hips.position;
            Vector3 hip = Vector3.Lerp(fromHip, toHip, weight);
            foreach (int i in skinBoneOrder)
            {
                Vector3 fromPosition = Motor.transform.TransformPoint(stanceFromPositions[i] + sharedLift);
                Vector3 toPosition = targetPositions[i];
                Quaternion from = Motor.transform.rotation * stanceFromRotations[i];
                Quaternion to = targetRotations[i];
                if (recoveringFromAirTurn && landingUpperBody[i])
                {
                    // Recover over one shoulder as a unit. Independent world-space blends
                    // can send the torso down the opposite arc from the neck near 180°.
                    Vector3 offset = Vector3.Lerp(matchSourceYaw * (fromPosition - fromHip),
                        removeTargetYaw * (toPosition - toHip), weight);
                    Quaternion matchedSource = matchSourceYaw * from;
                    if (skinBones[i] == head) matchedSource = matchHeadYaw * matchedSource;
                    else if (skinBones[i] == neck) matchedSource = matchNeckYaw * matchedSource;
                    skinBones[i].SetPositionAndRotation(hip + unwind * offset,
                        unwind * Quaternion.Slerp(matchedSource, removeTargetYaw * to, weight));
                }
                else
                {
                    skinBones[i].SetPositionAndRotation(Vector3.Lerp(fromPosition, toPosition, weight),
                        Quaternion.Slerp(from, to, weight));
                }
            }
            // Preserve the authored leg lengths while the pelvis transfers weight between stances.
            if (recoveringFromAirTurn)
            {
                // The board has already finished turning. Use the blended boot anchors
                // and knee directions before restoring the segment lengths below.
                left = LeftFoot.position;
                right = RightFoot.position;
                leftRotation = LeftFoot.rotation;
                rightRotation = RightFoot.rotation;
                leftKneePole = BendDirection(LeftThigh, LeftCalf, LeftFoot);
                rightKneePole = BendDirection(RightThigh, RightCalf, RightFoot);
            }
            // The mirrored stance has a different hip attachment. Carry that offset through
            // the same blend instead of snapping the thigh root on the first mirrored frame.
            LeftThigh.localPosition = Vector3.Lerp(LeftThigh.localPosition, leftThighOffset, weight);
            LeftCalf.localPosition = leftCalfOffset;
            LeftFoot.localPosition = leftFootOffset;
            RightThigh.localPosition = Vector3.Lerp(RightThigh.localPosition, rightThighOffset, weight);
            RightCalf.localPosition = rightCalfOffset;
            RightFoot.localPosition = rightFootOffset;
            // Upper-body blending must not drag the boots behind the snowboard's rotation.
            RestoreBootAnchors(left, right, leftRotation, rightRotation);
            Board.SetPositionAndRotation(boardPosition, boardRotation);
        }

        void ApplyUpperBodyFacing()
        {
            if (Mathf.Abs(UpperBodyYaw) < .001f) return;
            Vector3 left = LeftFoot.position, right = RightFoot.position;
            Quaternion leftRotation = LeftFoot.rotation, rightRotation = RightFoot.rotation;
            // Keep the pelvis and upper body facing along the ride direction. The leg chains
            // follow the rotating boot anchors without adding any twist to the authored waist.
            Hips.rotation = Quaternion.AngleAxis(UpperBodyYaw, transform.up) * Hips.rotation;
            RestoreBootAnchors(left, right, leftRotation, rightRotation);
        }

        void ApplyRidingFeedback(bool airSpin)
        {
            float ride = StateWeight(RideState);
            // During switch recovery the incoming Ride weight also blends the gaze, chest and knees.
            if (airSpin || ride <= .001f || !Motor ||
                Motor.Skills && Motor.Skills.TurningStance && !Motor.Skills.GroundSwitchRecovering)
            {
                chestCorrection = Quaternion.identity;
                hipCorrection = 0f;
                return;
            }

            // Frontside retains its authored pose. Fade the neutral correction as it enters a carve.
            float neutral = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(CarveInput) / .6f);
            float backside = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.27f, .92f, -CarveInput));
            float weight = ride * Mathf.Max(neutral, backside);
            float smoothing = 1f - Mathf.Exp(-Time.deltaTime / .08f);
            MatchKneeFlex(weight, smoothing);

            Vector3 up = Motor.Visual.up;
            Vector3 forward = Vector3.ProjectOnPlane(Motor.Velocity, up);
            forward = forward.sqrMagnitude > 1f ? forward.normalized : Motor.TravelForward;
            Vector3 toe = Vector3.ProjectOnPlane(RightFoot.TransformDirection(RightToeAxis), up).normalized;
            Vector3 chest = Vector3.Cross(ShoulderLine, neck.position - Spine.position);
            Vector3 openStance = Vector3.Slerp(forward, toe, .7f);
            float turn = Mathf.Clamp(Vector3.SignedAngle(Vector3.ProjectOnPlane(chest, up), openStance, up), -65f, 65f);
            Quaternion twist = Quaternion.AngleAxis(turn * neutral * ride, up);

            float reach = backside * ride;
            Vector3 inside = Vector3.Cross(forward, up);
            Vector3 tilt = Vector3.Slerp(up, inside, .52f);
            Quaternion lean = Quaternion.FromToRotation(twist * (neck.position - Spine.position), tilt);
            Quaternion correction = Quaternion.Slerp(Quaternion.identity, lean, reach * .65f) * twist;
            Quaternion basis = Quaternion.LookRotation(forward, up);
            chestCorrection = Quaternion.Slerp(chestCorrection, Quaternion.Inverse(basis) * correction * basis, smoothing);
            Spine.rotation = basis * chestCorrection * Quaternion.Inverse(basis) * Spine.rotation;

            float carvePose = ride * Mathf.SmoothStep(0f, 1f, -CarveInput / .21f);
            if (carvePose > .001f)
            {
                Transform shoulder = Mirrored ? leftArm : rightArm;
                Transform elbow = Mirrored ? leftForearm : rightForearm;
                Transform hand = Mirrored ? leftHand : rightHand;
                // Use the shoulders after the spine correction so the leading elbow banks with the chest.
                Vector3 across = (rightArm.position - leftArm.position).normalized;
                Vector3 torsoUp = Vector3.ProjectOnPlane(neck.position - Spine.position, across).normalized;
                Vector3 outward = Mirrored ? -across : across;
                Vector3 chestForward = Vector3.Cross(outward, torsoUp);
                Vector3 armForward = chestForward + forward * Mathf.Lerp(.7f, 1.25f, backside);
                Vector3 direction = outward * .72f + armForward - Vector3.Slerp(up, torsoUp, .35f) * .92f;
                float length = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, hand.position);
                Quaternion upperPose = shoulder.localRotation, lowerPose = elbow.localRotation;
                Reach(shoulder, elbow, hand, shoulder.position + direction.normalized * (length * .91f),
                    (outward + armForward * .4f).normalized);
                shoulder.localRotation = Quaternion.Slerp(upperPose, shoulder.localRotation, carvePose);
                elbow.localRotation = Quaternion.Slerp(lowerPose, elbow.localRotation, carvePose);
            }

            Vector3 headAxis = HeadForwardAxis;
            Vector3 gaze = (forward + up * (.045f + .12f * backside)).normalized;
            Quaternion look = Quaternion.FromToRotation(head.TransformDirection(headAxis), gaze);
            head.rotation = Quaternion.Slerp(Quaternion.identity, look, Mathf.Max(weight, carvePose)) * head.rotation;
            if (carvePose > .001f)
            {
                Vector3 headUp = neutralHeadUp;
                if (Mirrored) headUp.x = -headUp.x;
                Vector3 sight = head.TransformDirection(headAxis);
                float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(head.TransformDirection(headUp), sight),
                    Vector3.ProjectOnPlane(Vector3.up, sight), sight);
                head.rotation = Quaternion.AngleAxis(roll * carvePose, sight) * head.rotation;
            }
        }

        void ApplyTurnPosture()
        {
            if (!Motor) return;
            float carve = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.06f, .35f, Mathf.Abs(CarveInput)));
            float weight = Mathf.Clamp01(StateWeight(GroundSwitchState) + carve * StateWeight(RideState));
            if (weight <= .001f) return;

            Vector3 gaze = head.TransformDirection(HeadForwardAxis).normalized;
            float pitch = Mathf.Asin(Mathf.Clamp(gaze.y, -1f, 1f)) * Mathf.Rad2Deg;
            float lift = Mathf.Max(0f, -4f - pitch) * weight;
            Vector3 pitchAxis = Vector3.Cross(gaze, Vector3.up).normalized;
            neck.rotation = Quaternion.AngleAxis(lift * .4f, pitchAxis) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(lift * .6f, pitchAxis) * head.rotation;

            // Transfer reach between the two shoulders as they trade the lead during a switch.
            Vector3 forward = Motor.TravelForward;
            float lead = Vector3.Dot(leftArm.position - rightArm.position, forward);
            Extend(leftArm, leftForearm, leftHand, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.09f, 0f, lead)) * weight);
            Extend(rightArm, rightForearm, rightHand, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.09f, 0f, -lead)) * weight);

            void Extend(Transform shoulder, Transform elbow, Transform wrist, float amount)
            {
                if (amount <= .001f) return;
                Vector3 reach = wrist.position - shoulder.position;
                float length = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position);
                Vector3 direction = (reach.normalized + forward * .45f + Vector3.up * .2f).normalized;
                Vector3 target = shoulder.position + direction * (length * .997f);
                Reach(shoulder, elbow, wrist, Vector3.Lerp(wrist.position, target, amount));
            }
        }

        void MatchKneeFlex(float weight, float smoothing)
        {
            if (weight <= .001f && Mathf.Abs(hipCorrection) <= .0001f) return;
            Vector3 left = LeftFoot.position, right = RightFoot.position;
            Vector3 across = (right - left).normalized;
            float low = -.18f, high = .18f;
            // Shift the pelvis along the board until the two legs have the same knee angle.
            // Boots retain their authored anchors, including on a banked board.
            float lowError = KneeError(low), highError = KneeError(high);
            if (lowError * highError > 0f)
            {
                if (Mathf.Abs(lowError) < Mathf.Abs(highError)) high = low;
                else low = high;
            }
            else
            {
                for (int i = 0; i < 9; i++)
                {
                    float middle = (low + high) * .5f;
                    if (KneeError(middle) * lowError > 0f) low = middle;
                    else high = middle;
                }
            }
            Quaternion leftRotation = LeftFoot.rotation, rightRotation = RightFoot.rotation;
            Vector3 boardPosition = Board.position;
            Quaternion boardRotation = Board.rotation;
            hipCorrection = Mathf.Lerp(hipCorrection, (low + high) * .5f * weight, smoothing);
            Hips.position += across * hipCorrection;
            RestoreBootAnchors(left, right, leftRotation, rightRotation);
            Board.SetPositionAndRotation(boardPosition, boardRotation);

            float KneeError(float offset) => KneeCosine(LeftThigh, LeftCalf, LeftFoot, across * offset)
                - KneeCosine(RightThigh, RightCalf, RightFoot, across * offset);
        }

        static float KneeCosine(Transform thigh, Transform calf, Transform foot, Vector3 hipShift)
        {
            float a = Vector3.Distance(thigh.position, calf.position);
            float b = Vector3.Distance(calf.position, foot.position);
            float reachSquared = (thigh.position + hipShift - foot.position).sqrMagnitude;
            return (a * a + b * b - reachSquared) / (2f * a * b);
        }

        void LiftTrailingFoot()
        {
            float weight = StateWeight(AirState);
            if (!Motor || weight <= 0f) return;

            // Mirroring swaps the visible legs. In both bindings the source left boot leads.
            Vector3 pivot = LeftFoot.position;
            Vector3 span = RightFoot.position - pivot;
            Vector3 up = Motor.Visual.up;
            if (Vector3.Dot(span, up) >= 0f) return;

            // As Takeoff blends into Air, lift the tail about the leading boot without sliding either binding.
            Quaternion level = Quaternion.FromToRotation(span, Vector3.ProjectOnPlane(span, up));
            Quaternion tilt = Quaternion.Slerp(Quaternion.identity, level, weight);
            Vector3 boardPosition = pivot + tilt * (Board.position - pivot);
            Quaternion boardRotation = tilt * Board.rotation;
            Quaternion rearRotation = tilt * RightFoot.rotation;
            Reach(RightThigh, RightCalf, RightFoot, pivot + tilt * span, rightKneePole);
            RightFoot.rotation = rearRotation;
            LeftFoot.rotation = tilt * LeftFoot.rotation;
            Board.SetPositionAndRotation(boardPosition, boardRotation);
        }

        void ResizeBoard()
        {
            unscaledBoard = Board.localScale;
            Vector3 gripInBoard = Board.InverseTransformPoint(rightHand.position);
            Board.localScale = Vector3.Scale(unscaledBoard, BoardScale);
            Board.position += Board.forward * BoardCenterOffset;
            float methodWeight = StateWeight(MethodEnterState) + StateWeight(MethodHoldState) + StateWeight(MethodReleaseState);
            if (methodWeight <= .001f) return;
            // Keep the Method grip on the resized edge.
            Vector3 wrist = Vector3.Lerp(rightHand.position, Board.TransformPoint(gripInBoard), methodWeight);
            Reach(rightArm, rightForearm, rightHand, wrist);
        }

        void RestoreBootAnchors(Vector3 left, Vector3 right, Quaternion leftRotation, Quaternion rightRotation)
        {
            // A nearly straight landing pose needs a little knee room as the board passes sideways.
            // Lower the pelvis only as much as needed to reach both unchanged boot anchors.
            float drop = Mathf.Max(RequiredHipDrop(LeftThigh, LeftCalf, LeftFoot, left),
                RequiredHipDrop(RightThigh, RightCalf, RightFoot, right));
            Hips.position -= transform.up * drop;
            Reach(LeftThigh, LeftCalf, LeftFoot, left, leftKneePole);
            Reach(RightThigh, RightCalf, RightFoot, right, rightKneePole);
            LeftFoot.rotation = leftRotation;
            RightFoot.rotation = rightRotation;
        }

        float RequiredHipDrop(Transform thigh, Transform calf, Transform foot, Vector3 target)
        {
            float reach = Vector3.Distance(thigh.position, calf.position) + Vector3.Distance(calf.position, foot.position) - .0005f;
            Vector3 offset = thigh.position - target;
            float height = Vector3.Dot(offset, transform.up);
            float sidewaysSquared = Vector3.ProjectOnPlane(offset, transform.up).sqrMagnitude;
            float availableHeight = Mathf.Sqrt(Mathf.Max(0f, reach * reach - sidewaysSquared));
            return Mathf.Max(0f, height - availableHeight);
        }

        void AlignBootHeadings()
        {
            // Align in board space and leave the authored ankle position and boot pitch intact.
            Vector3 normal = Board.up;
            Vector3 target = Vector3.ProjectOnPlane(RightFoot.TransformDirection(RightToeAxis), normal);
            Vector3 current = Vector3.ProjectOnPlane(LeftFoot.TransformDirection(LeftToeAxis), normal);
            if (target.sqrMagnitude < .25f || current.sqrMagnitude < .25f) return;
            float yaw = Vector3.SignedAngle(current, target, normal);
            LeftFoot.rotation = Quaternion.AngleAxis(yaw, normal) * LeftFoot.rotation;
        }

        void SetPoseReflection(bool reflected)
        {
            if (poseReflected == reflected) return;
            poseReflected = reflected;
            for (int i = 1; i < mirroredNodes.Length; i++)
            {
                Transform bone = mirroredNodes[i];
                Vector3 p = bone.localPosition;
                Quaternion q = bone.localRotation;
                bone.localPosition = new Vector3(-p.x, p.y, p.z);
                bone.localRotation = new Quaternion(q.x, -q.y, -q.z, q.w);
            }
        }

        float GroundPoseWeight()
        {
            if (!animator || !animator.isInitialized) return 0f;
            float current = Contact(animator.GetCurrentAnimatorStateInfo(0).fullPathHash);
            if (!animator.IsInTransition(0)) return current;
            float next = Contact(animator.GetNextAnimatorStateInfo(0).fullPathHash);
            return Mathf.SmoothStep(current, next, animator.GetAnimatorTransitionInfo(0).normalizedTime);
        }

        static float Contact(int state) => state == RideState || state == LandState ? 1f : 0f;

        float StateWeight(int state)
        {
            if (!animator || !animator.isInitialized) return 0f;
            float current = animator.GetCurrentAnimatorStateInfo(0).fullPathHash == state ? 1f : 0f;
            if (!animator.IsInTransition(0)) return current;
            float next = animator.GetNextAnimatorStateInfo(0).fullPathHash == state ? 1f : 0f;
            return Mathf.SmoothStep(current, next, animator.GetAnimatorTransitionInfo(0).normalizedTime);
        }

        public void Compress(float drop)
        {
            Vector3 left = LeftFoot.position, right = RightFoot.position;
            Quaternion leftRotation = LeftFoot.rotation, rightRotation = RightFoot.rotation;
            // Fast and heavy carve poses already sit low. Use the remaining travel.
            float hipHeight = Vector3.Dot(Hips.position - (left + right) * .5f, transform.up);
            drop = Mathf.Min(drop, Mathf.Max(0, (hipHeight - .13f) * .62f));
            Hips.position -= transform.up * drop;
            Spine.rotation = Quaternion.AngleAxis(drop * 55f, transform.right) * Spine.rotation;
            Reach(LeftThigh, LeftCalf, LeftFoot, left);
            Reach(RightThigh, RightCalf, RightFoot, right);
            LeftFoot.rotation = leftRotation;
            RightFoot.rotation = rightRotation;
        }

        public static void Reach(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 bendHint = default)
        {
            Vector3 start = upper.position;
            float a = Vector3.Distance(start, lower.position);
            float b = Vector3.Distance(lower.position, end.position);
            Vector3 axis = (target - start).normalized;
            float distance = Mathf.Clamp(Vector3.Distance(start, target), Mathf.Abs(a - b) + .0001f, a + b - .0001f);
            Vector3 bend = Vector3.ProjectOnPlane(bendHint.sqrMagnitude > .5f ? bendHint : lower.position - start, axis).normalized;
            if (bend.sqrMagnitude < .5f) bend = Vector3.ProjectOnPlane(upper.up, axis).normalized;
            float along = (a * a - b * b + distance * distance) / (2f * distance);
            Vector3 elbow = start + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(lower.position - start, elbow - start) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, start + axis * distance - lower.position) * lower.rotation;
        }
    }
}

