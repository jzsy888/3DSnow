using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SnowGame.Prototype.Editor
{
    // Batch entry: -executeMethod SnowGame.Prototype.Editor.PrototypeSmoke.Run (without -quit).
    [InitializeOnLoad]
    public static class PrototypeSmoke
    {
        const string Key = "SnowGame.M0Smoke";
        static int stage;
        static float started;
        static float beforeSpeed;
        static float beforeX;
        static Vector3 speedSamplePosition;
        static Quaternion previousSpinePose;
        static float previousCarveBlend;
        static float largestCarveBlendStep;
        static float largestSpineStep;
        static Quaternion previousBoardPose;
        static Quaternion previousLeftKnee, previousRightKnee;
        static float largestBoardStep, largestKneeStep;
        static bool sawStanceSettle;
        static float turnTravel, previousTurnAngle;
        static float signedTurnTravel;
        static float stanceStartHipHeight, windupDrop;
        static float largestHeadYaw;
        static float previousBodyYaw, landingBodyTravel, landingEntryYaw;
        static bool turnEntryMirrored;
        static Quaternion previousHeadRotation;
        static bool wasGroundSwitching;
        static float footAxisTravel, previousFootAxisAngle, largestFootAxisStep;
        static Vector3 headFacingAxis;
        static bool crossedNeutral;
        static float pausedTime;
        static double pausedWall;
        static double deadline;
        static int jumps;
        static string results = "";
        static bool skillsMode;
        static bool freestyleMode;
        static PrototypeSmoke()
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }
        public static void Run()
        {
            EditorSceneManager.OpenScene(PrototypeBuild.ScenePath);
            SessionState.SetBool(Key, true);
            EditorApplication.isPlaying = true;
        }
        public static void RunSkills()
        {
            EditorSceneManager.OpenScene(PrototypeBuild.M1ScenePath);
            SessionState.SetBool(Key, true);
            EditorApplication.isPlaying = true;
        }
        public static void RunSkillsFocused()
        {
            SessionState.SetBool("SnowGame.SkillsFocused", true);
            RunSkills();
        }
        // Batch entry: -executeMethod SnowGame.Prototype.Editor.PrototypeSmoke.RunFreestyle (without -quit).
        public static void RunFreestyle()
        {
            stage = 0; deadline = 0; results = "";
            EditorSceneManager.OpenScene(PrototypeBuild.FreestyleScenePath);
            SessionState.SetBool(Key, true);
            EditorApplication.isPlaying = true;
        }
        static void OnLog(string message, string stack, LogType type)
        {
            if (SessionState.GetBool(Key, false) && (type == LogType.Exception || type == LogType.Error || type == LogType.Assert))
                End(false, message + "\n" + stack);
        }
        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            results += "PASS " + label + "\n";
        }
        static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying) return;
            try
            {
                if (deadline == 0) deadline = EditorApplication.timeSinceStartup + 180;
                if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Smoke timeout");
                var game = UnityEngine.Object.FindObjectOfType<PrototypeGame>();
                if (!game || !game.Rider) return;
                // Fixed capture timestep makes the simulation independent of headless render cadence.
                if (stage == 0)
                {
                    Time.captureDeltaTime = 1f / 60;
                    skillsMode = game.EnableSkills;
                    freestyleMode = game.EnableFreestyle;
                    if (SessionState.GetBool("SnowGame.RequireRider", false))
                    {
                        Check(game.Rider.GetComponentInChildren<RiderAnimationBridge>() != null, "Authored Blender rider instantiated");
                        var skins = game.Rider.GetComponentsInChildren<SkinnedMeshRenderer>();
                        var skin = Array.Find(skins, candidate => candidate.name.Contains("Body"));
                        if (!skin && skins.Length > 0) skin = skins[0];
                        Check(skin != null && skin.bones.Length >= 10, "Skinned mesh and bone binding loaded");
                        var animator = game.Rider.GetComponentInChildren<Animator>();
                        Check(animator != null && animator.runtimeAnimatorController != null && !animator.applyRootMotion, "Animation controller preserves physics authority");
                        Check(skin.sharedMaterial.GetTexture("_BumpMap") != null && skin.sharedMaterial.GetTexture("_MetallicGlossMap") != null, "PBR normal and packed mask connected");
                        SessionState.SetBool("SnowGame.RequireRider", false);
                    }
                    if (game.Paused) game.TogglePause();
                    if (freestyleMode)
                    {
                        VerifyFreestyle(game);
                        started = Time.time; stage = 20;
                        return;
                    }
                    if (game.EnableSkills) VerifyRules(game);
                    started = Time.time; stage = 1;
                    if (SessionState.GetBool("SnowGame.SkillsFocused", false)) { SessionState.SetBool("SnowGame.SkillsFocused", false); stage = 10; }
                }
                float elapsed = Time.time - started;
                switch (stage)
                {
                    case 1:
                        if (elapsed < 9) break;
                        Check(game.Rider.Speed > 4, "Downhill acceleration");
                        Check(game.Rider.Grounded, "Stable slope contact");
                        jumps = game.Rider.JumpCount;
                        game.Controls.Jump(); started = Time.time; stage = 2; break;
                    case 2:
                        if (elapsed < .15f) break;
                        Check(game.Rider.JumpCount == jumps + 1 && !game.Rider.Grounded, "Ground jump detaches");
                        game.Controls.Jump(); started = Time.time; stage = 3; break;
                    case 3:
                        if (elapsed < 2) break;
                        Check(game.Rider.JumpCount == jumps + 1, "No air double jump");
                        Check(game.Rider.Grounded && game.Rider.LandingCount > 0, "Jump lands on slope");
                        beforeSpeed = game.Rider.Speed; game.Controls.SetBrake(true); started = Time.time; stage = 4; break;
                    case 4:
                        if (elapsed < 1.5f) break;
                        Check(game.Rider.Speed < beforeSpeed * .65f, "Brake reduces speed");
                        game.Controls.SetBrake(false); beforeX = game.Rider.transform.position.x;
                        game.Controls.SetSteer(.7f); started = Time.time; stage = 5; break;
                    case 5:
                        if (elapsed < 1.5f) break;
                        Check(game.Rider.transform.position.x > beforeX + .3f, "Right steering changes path");
                        game.Controls.SetSteer(0); game.RequestRespawn(true); started = Time.time; stage = 6; break;
                    case 6:
                        if (elapsed < 1) break;
                        Check(game.Respawns == 1 && Mathf.Abs(game.Rider.transform.position.x) < .3f, "Manual checkpoint recovery");
                        game.TogglePause(); pausedTime = game.RaceTime; pausedWall = EditorApplication.timeSinceStartup; stage = 7; break;
                    case 7:
                        if (EditorApplication.timeSinceStartup - pausedWall < .25) break;
                        Check(game.Paused && Mathf.Abs(game.RaceTime - pausedTime) < .001f, "Pause freezes race time");
                        game.TogglePause(); game.Restart(); started = Time.time; stage = 8; break;
                    case 8:
                        if (elapsed < 4) break;
                        Check(game.Respawns == 0 && game.RaceTime < 2, "Restart clears session");
                        started = Time.time; stage = 9; break;
                    case 9:
                        if (!game.Finished && elapsed < 90) break;
                        Check(game.Finished, "Complete continuous slope and finish");
                        Check(game.Respawns == 0, "No uncommanded respawn on center line");
                        Check(game.Rider.LandingCount > 0, "Terrain humps create recoverable landings");
                        if (game.EnableSkills)
                        {
                            Check(game.Course.Next == game.Course.GateZ.Length, "All gates resolved at finish");
                            Check(game.Course.Missed > 0 && Mathf.Abs(game.FinalTime - game.RaceTime - game.Course.Penalty) < .01f, "Missed gates contribute exactly once to final time");
                            game.Restart(); started = Time.time; stage = 10;
                        }
                        else End(true, "M0 physics and flow smoke complete");
                        break;
                    case 10:
                        if (elapsed < 8) break;
                        Check(game.Course.Next == 0 && game.Skills.SuccessfulGrabs == 0, "M1 restart clears gates and skills");
                        game.Controls.Jump(); started = Time.time; stage = 11; break;
                    case 11:
                        if (elapsed < .12f) break;
                        game.Controls.SetTrick(true); started = Time.time; stage = 12; break;
                    case 12:
                        if (elapsed < .3f) break;
                        game.Controls.SetTrick(false); started = Time.time; stage = 13; break;
                    case 13:
                        if (elapsed < 1.6f) break;
                        Check(game.Skills.SuccessfulGrabs == 1, "Actual Rigidbody jump grab and stable landing [" + game.Skills.Feedback + "]");
                        game.Controls.Jump(); started = Time.time; stage = 14; break;
                    case 14:
                        if (elapsed < .1f) break;
                        game.Controls.Spin(); started = Time.time; stage = 15; break;
                    case 15:
                        if (elapsed < .25f) break;
                        Check(game.Skills.VisualYaw > 110, "180 rotation reaches its main phase within a quarter-second");
                        var spinAnimator = game.Rider.GetComponentInChildren<Animator>();
                        Check(spinAnimator.HasState(0, Animator.StringToHash("Spin180Right"))
                            && spinAnimator.HasState(0, Animator.StringToHash("Spin180Left")), "Dedicated 180 animation clips imported");
                        Check(spinAnimator.GetCurrentAnimatorStateInfo(0).IsName("Spin180Right")
                            || spinAnimator.GetNextAnimatorStateInfo(0).IsName("Spin180Right"), "180 animation plays during rotation");
                        started = Time.time; stage = 16; break;
                    case 16:
                        if (elapsed < 1.6f) break;
                        Check(game.Skills.SuccessfulSpins == 1 && game.Skills.Switch, "One-button Rigidbody 180 and switch landing [" + game.Skills.Feedback + "]");
                        game.Controls.SetSteer(.7f); started = Time.time; stage = 160; break;
                    case 160:
                        if (elapsed < .25f) break;
                        Check(Vector3.Dot(game.Rider.Visual.up, Vector3.right) > .08f, "Switch stance leans right for right steering");
                        game.Controls.SetSteer(-.7f); started = Time.time; stage = 161; break;
                    case 161:
                        if (elapsed < .3f) break;
                        Check(Vector3.Dot(game.Rider.Visual.up, Vector3.right) < -.08f, "Switch stance leans left for left steering");
                        game.Controls.SetSteer(0); game.RequestRespawn(true); started = Time.time; stage = 17; break;
                    case 17:
                        if (elapsed < 1) break;
                        Check(!game.Skills.Active && !game.Skills.Switch, "Respawn cancels skills and restores checkpoint stance");
                        End(true, "M1 rules and Play Mode smoke complete"); break;
                    case 20:
                        if (game.RaceTime < 1) break;
                        var stick = game.GetComponentInChildren<PrototypeJoystick>();
                        var touchZone = (RectTransform)stick.transform;
                        var firstTouch = new Vector2(-touchZone.rect.width * .2f, 0);
                        var pointer = new PointerEventData(EventSystem.current) { pointerId = 71,
                            position = RectTransformUtility.WorldToScreenPoint(null, touchZone.TransformPoint(firstTouch)) };
                        stick.OnPointerDown(pointer);
                        Check(stick.Base.gameObject.activeSelf && Vector2.Distance(stick.Base.anchoredPosition, firstTouch) < 2,
                            "Floating joystick appears at the first touch point");
                        stick.OnPointerUp(pointer);
                        var secondTouch = new Vector2(touchZone.rect.width * .2f, 0);
                        pointer.position = RectTransformUtility.WorldToScreenPoint(null, touchZone.TransformPoint(secondTouch));
                        stick.OnPointerDown(pointer);
                        Check(stick.Base.gameObject.activeSelf && Vector2.Distance(stick.Base.anchoredPosition, secondTouch) < 2,
                            "Floating joystick moves to a new touch point");
                        pointer.position = RectTransformUtility.WorldToScreenPoint(null, touchZone.TransformPoint(secondTouch + new Vector2(50, 50)));
                        stick.OnDrag(pointer);
                        Check(game.Controls.Steer > .8f && game.Controls.Throttle == 1, "Floating joystick drag drives both axes");
                        stick.OnPointerUp(pointer);
                        Check(!stick.Base.gameObject.activeSelf && game.Controls.Steer == 0 && game.Controls.Throttle == 0,
                            "Floating joystick hides and releases input");
                        game.Controls.SetJoystick(new Vector2(.7f, .7f));
                        Check(game.Controls.Steer > .99f && game.Controls.Throttle == 1 && !game.Controls.Brake,
                            "Joystick diagonal combines full acceleration and right steering");
                        game.Controls.SetJoystick(new Vector2(0, .4f));
                        Check(game.Controls.Steer == 0 && game.Controls.Throttle == .5f, "Joystick half-up selects medium speed");
                        game.Controls.SetJoystick(new Vector2(-.7f, -.7f));
                        Check(game.Controls.Steer < -.99f && game.Controls.Brake && game.Controls.Throttle == 0,
                            "Joystick down-left combines brake and left steering");
                        game.Controls.SetJoystick(Vector2.zero);
                        Check(game.Controls.Steer == 0 && !game.Controls.Brake && game.Controls.Throttle == 0,
                            "Joystick release returns to center");
                        Bounds board = SnowboardBounds(game.Rider);
                        float snowHeight = game.HeightAt(board.center.x, board.center.z);
                        Check(board.min.y > snowHeight - .1f && board.min.y < snowHeight + .15f,
                            "Snowboard sits at the snow surface [board=" + board.min.y + " snow=" + snowHeight + "]");
                        var boardRig = game.Rider.GetComponentInChildren<FreestyleRiderRig>();
                        Check(Mathf.Abs(boardRig.Board.lossyScale.x * 1.35f - 1.28f) < .02f &&
                            Mathf.Abs(boardRig.Board.lossyScale.z * .44f - .395f) < .003f,
                            "Freestyle snowboard measures 1.28 m by 0.395 m");
                        // Keep ground-only checks on the original bypass section, away from the finish.
                        // Extending the course must not move this acceleration test into the finish gate.
                        float testZ = 884f;
                        game.Rider.ResetAt(new Vector3(-23f, game.HeightAt(-23f, testZ) + .85f, testZ));
                        game.Controls.SetThrottle(1); started = Time.time; stage = 21; break;
                    case 21:
                        if (elapsed < 6.35f) break;
                        Check(Mathf.Abs(game.Rider.Speed - SnowboardMotor.FullThrottleSpeed) < .35f,
                            "Full throttle reaches the tuned 32 m/s top speed [speed=" + game.Rider.Speed + "]");
                        CheckFreestyleFraming(game.Rider);
                        CheckFreestyleLeadFoot(game.Rider, true);
                        CheckParallelBoots(game.Rider);
                        var glideRig = game.Rider.GetComponentInChildren<FreestyleRiderRig>();
                        float leftBend = KneeAngle(glideRig.LeftThigh, glideRig.LeftCalf, glideRig.LeftFoot);
                        float rightBend = KneeAngle(glideRig.RightThigh, glideRig.RightCalf, glideRig.RightFoot);
                        Check(Mathf.Abs(leftBend - rightBend) < 4f,
                            "Straight glide matches both knee bends [left=" + leftBend + " right=" + rightBend + "]");
                        var effects = game.GetComponentInChildren<SnowContactEffects>();
                        Check(effects.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) > 0 &&
                            effects.GetComponentInChildren<ParticleSystem>().particleCount == 0,
                            "Straight glide leaves a track without spray");
                        speedSamplePosition = game.Rider.transform.position; started = Time.time; stage = 215; break;
                    case 215:
                        if (elapsed < .5f) break;
                        float measuredSpeed = Vector3.ProjectOnPlane(game.Rider.transform.position - speedSamplePosition, Vector3.up).magnitude / elapsed;
                        Check(Mathf.Abs(game.Rider.TravelSpeed - measuredSpeed) < .25f,
                            "Displayed speed matches measured travel [HUD=" + game.Rider.TravelSpeed + ", travel=" + measuredSpeed
                            + " z=" + game.Rider.transform.position.z + " running=" + game.Rider.Running
                            + " paused=" + game.Paused + " resets=" + game.Respawns + " feedback=" + game.Skills.Feedback + "]");
                        beforeSpeed = game.Rider.Speed;
                        beforeX = game.Rider.transform.position.x; game.Controls.SetSteer(1); started = Time.time; stage = 211; break;
                    case 211:
                        if (elapsed < .45f) break;
                        Check(game.Rider.transform.position.x > beforeX + .5f, "Freestyle turn changes the travel path promptly");
                        Check(game.Rider.Speed < beforeSpeed - 1f && Mathf.Abs(game.Rider.SpeedCap - SnowboardMotor.FullThrottleSpeed * .5f) < .01f,
                            "Heavy carve slows gradually towards half speed");
                        Check(game.GetComponentInChildren<SnowContactEffects>().GetComponentInChildren<ParticleSystem>().particleCount > 0,
                            "A grounded carve throws snow");
                        previousCarveBlend = game.Rider.GetComponentInChildren<Animator>().GetFloat("Steer");
                        previousSpinePose = CarveSpinePose(game.Rider);
                        var carveRig = game.Rider.GetComponentInChildren<FreestyleRiderRig>();
                        previousBoardPose = Quaternion.Inverse(carveRig.transform.rotation) * carveRig.Board.rotation;
                        previousLeftKnee = carveRig.LeftCalf.localRotation;
                        previousRightKnee = carveRig.RightCalf.localRotation;
                        largestBoardStep = largestKneeStep = 0f;
                        largestCarveBlendStep = largestSpineStep = 0f;
                        crossedNeutral = false;
                        game.Controls.SetSteer(-1f); started = Time.time; stage = 214; break;
                    case 214:
                        float blend = game.Rider.GetComponentInChildren<Animator>().GetFloat("Steer");
                        Quaternion spinePose = CarveSpinePose(game.Rider);
                        var reverseRig = game.Rider.GetComponentInChildren<FreestyleRiderRig>();
                        Quaternion boardPose = Quaternion.Inverse(reverseRig.transform.rotation) * reverseRig.Board.rotation;
                        largestBoardStep = Mathf.Max(largestBoardStep, Quaternion.Angle(previousBoardPose, boardPose));
                        largestKneeStep = Mathf.Max(largestKneeStep,
                            Mathf.Max(Quaternion.Angle(previousLeftKnee, reverseRig.LeftCalf.localRotation),
                                Quaternion.Angle(previousRightKnee, reverseRig.RightCalf.localRotation)));
                        previousLeftKnee = reverseRig.LeftCalf.localRotation;
                        previousRightKnee = reverseRig.RightCalf.localRotation;
                        previousBoardPose = boardPose;
                        largestCarveBlendStep = Mathf.Max(largestCarveBlendStep, Mathf.Abs(blend - previousCarveBlend));
                        largestSpineStep = Mathf.Max(largestSpineStep, Quaternion.Angle(previousSpinePose, spinePose));
                        crossedNeutral |= Mathf.Abs(blend) < .12f;
                        previousCarveBlend = blend;
                        previousSpinePose = spinePose;
                        if (elapsed < .64f) break;
                        Check(crossedNeutral && blend > .55f && largestCarveBlendStep < .13f && largestSpineStep < 6f,
                            "Full carve reversal blends across center [largest torso step=" + largestSpineStep + " deg]");
                        Check(largestBoardStep < 5f && largestKneeStep < 8f,
                            "Board and knees change smoothly [board step=" + largestBoardStep + " deg, knee step=" + largestKneeStep + " deg]");
                        game.Controls.SetSteer(0); game.Controls.SetThrottle(0);
                        beforeSpeed = game.Rider.Speed; started = Time.time; stage = 213; break;
                    case 213:
                        if (elapsed < .7f) break;
                        Check(Mathf.Abs(game.Rider.SpeedCap - SnowboardMotor.CruiseSpeed) < .01f, "Releasing throttle restores the cruise target");
                        Check(game.Rider.Speed < beforeSpeed && game.Rider.Speed > SnowboardMotor.CruiseSpeed,
                            "Speed eases back to cruise [before=" + beforeSpeed + " after=" + game.Rider.Speed + "]");
                        game.Restart(); stage = 212; break;
                    case 212:
                        if (game.RaceTime < 1) break;
                        game.Controls.SetThrottle(.5f); started = Time.time; stage = 22; break;
                    case 22:
                        if (elapsed < .2f) break;
                        Check(Mathf.Abs(game.Rider.SpeedCap - SnowboardMotor.HalfThrottleSpeed) < .01f,
                            "Half throttle selects the 20 m/s target");
                        sawStanceSettle = false;
                        var head = Array.Find(game.Rider.GetComponentsInChildren<Transform>(), bone => bone.name == "Bip001 Head");
                        headFacingAxis = head.InverseTransformDirection(Vector3.forward);
                        BeginTurnMeasurement(game.Rider);
                        game.Controls.Spin(); started = Time.time; stage = 220; break;
                    case 220:
                        MeasureTurn(game.Rider);
                        if (elapsed < .54f) break;
                        Check(windupDrop > .035f, "Ground turn visibly loads the knees during rotation [drop=" + windupDrop + "]");
                        var switchAnimator = game.Rider.GetComponentInChildren<Animator>();
                        Check(game.Skills.GroundSwitching && game.Skills.RightFootForward && !game.Skills.Switch &&
                            game.Skills.VisualYaw > 65f && game.Skills.VisualYaw < 155f &&
                            switchAnimator.GetCurrentAnimatorStateInfo(0).IsName("GroundSwitch"),
                            "Ground Q uses a full animated turn with the aerial spin rhythm");
                        var switchingRig = game.Rider.GetComponentInChildren<FreestyleRiderRig>();
                        Check(switchingRig.Mirrored != game.Skills.RightFootForward &&
                            switchingRig.StanceBlendProgress > .2f && switchingRig.StanceBlendProgress < .8f,
                            "Body is already changing stance while the board is midway through the turn");
                        CheckParallelBoots(game.Rider);
                        stage = 221; break;
                    case 221:
                        MeasureTurn(game.Rider);
                        if (game.Skills.SettlingStance)
                        {
                            Check(Mathf.Abs(game.Skills.VisualYaw - 180f) < .01f, "Board stops at 180 while the stance settles");
                            sawStanceSettle |= Mathf.Abs(game.Skills.UpperBodyYaw + 180f) < .01f;
                        }
                        if (elapsed < 1.65f) break;
                        Check(sawStanceSettle, "Upper body stays facing downhill while the stance settles");
                        Check(turnTravel > 175f && turnTravel < 185f, "Ground switch rotates the board once by 180 [" + turnTravel + "]");
                        Check(signedTurnTravel > 175f && signedTurnTravel < 185f,
                            "First stance change follows the clockwise arc [" + signedTurnTravel + "]");
                        Check(largestHeadYaw < 35f, "Upper body stays forward throughout the first switch [max head yaw=" + largestHeadYaw + "]");
                        Check(footAxisTravel > 160f && footAxisTravel < 210f && largestFootAxisStep < 25f,
                            "Visible boot anchors complete one smooth half-turn [travel=" + footAxisTravel + " max step=" + largestFootAxisStep + "]");
                        CheckFreestyleLeadFoot(game.Rider, false);
                        CheckParallelBoots(game.Rider);
                        CheckGroundSwitchFacing(game.Rider);
                        Check(game.Skills.Score == 0 && game.Skills.SuccessfulSpins == 0, "Ground stance change earns no aerial trick score");
                        BeginTurnMeasurement(game.Rider);
                        game.Controls.Spin(); started = Time.time; stage = 222; break;
                    case 222:
                        MeasureTurn(game.Rider);
                        if (elapsed < 1.65f) break;
                        Check(turnTravel > 175f && turnTravel < 185f, "Second switch rotates the board only another 180 [" + turnTravel + "]");
                        Check(signedTurnTravel < -175f && signedTurnTravel > -185f,
                            "Return stance change follows the counterclockwise arc [" + signedTurnTravel + "]");
                        Check(largestHeadYaw < 35f, "Upper body stays forward throughout the return switch [max head yaw=" + largestHeadYaw + "]");
                        Check(footAxisTravel > 160f && footAxisTravel < 210f && largestFootAxisStep < 25f,
                            "Return switch preserves the visible boot trajectory [travel=" + footAxisTravel + " max step=" + largestFootAxisStep + "]");
                        CheckFreestyleLeadFoot(game.Rider, true);
                        CheckGroundSwitchFacing(game.Rider);
                        game.Rider.ResetAt(new Vector3(0f, game.HeightAt(8f) + .85f, 8f));
                        started = Time.time; stage = 223; break;
                    case 223:
                        if (elapsed < .22f || !game.Rider.Grounded) break;
                        jumps = game.Rider.JumpCount; game.Controls.Jump(); started = Time.time; stage = 23; break;
                    case 23:
                        if (elapsed < 2) break;
                        Check(game.Rider.ChargeSeconds >= 1.8f, "Held jump accumulates charge while carving is available");
                        Check(game.Rider.GetComponentInChildren<FreestyleRiderRig>().ChargeWeight > .95f, "Charge compresses the freestyle rig");
                        game.Controls.ReleaseJump(); started = Time.time; stage = 24; break;
                    case 24:
                        if (elapsed < .2f) break;
                        Check(game.Rider.JumpCount == jumps + 1 && !game.Rider.Grounded, "Releasing charge creates one jump");
                        Check(game.Rider.LastJumpHeight > SnowboardMotor.FreestyleJumpHeight(0, false),
                            "Holding jump raises the takeoff height");
                        started = Time.time; stage = 25; break;
                    case 25:
                        if (elapsed < 2 && !game.Rider.Grounded) break;
                        Check(game.Rider.Grounded && game.Rider.LandingCount > 0 && game.Respawns == 0, "Charged jump lands without unintended respawn");
                        game.Controls.SetThrottle(1); stage = 26; break;
                    case 26:
                        if (game.Rider.transform.position.z < PrototypeGame.FreestyleJumpZ[0] - 95f) break;
                        game.Controls.Jump(); started = Time.time; stage = 27; break;
                    case 27:
                        if (game.Rider.transform.position.z < PrototypeGame.FreestyleJumpZ[0] - 14f) break;
                        Check(game.Rider.ChargeSeconds > 2, "First jump permits advance charge");
                        game.Controls.ReleaseJump(); started = Time.time; stage = 28; break;
                    case 28:
                        if (elapsed < .15f) break;
                        Check(!game.Rider.Grounded, "First jump creates air time for Method Air");
                        game.Controls.SetTrick(true); started = Time.time; stage = 29; break;
                    case 29:
                        if (elapsed < .35f) break;
                        var method = game.Rider.GetComponentInChildren<Animator>();
                        Check(method.GetCurrentAnimatorStateInfo(0).IsName("MethodHold"), "Method hold plays while the grab input is held");
                        game.Controls.SetTrick(false); started = Time.time; stage = 301; break;
                    case 301:
                        if (elapsed < .2f) break;
                        BeginTurnMeasurement(game.Rider);
                        game.Controls.SetJoystick(new Vector2(-.7f, .7f)); stage = 30; break;
                    case 30:
                        MeasureTurn(game.Rider);
                        if (game.Skills.VisualYaw <= -166f) game.Controls.SetJoystick(Vector2.up);
                        if (elapsed < 4f && game.Skills.SuccessfulGrabs == 0 && game.Skills.Active) break;
                        Check(game.Skills.SuccessfulGrabs > 0 && game.Skills.Score >= 100,
                            "Method Air scores after stable landing [" + game.Skills.Feedback + " grounded=" + game.Rider.Grounded
                            + " z=" + game.Rider.transform.position.z + " jumpHeight=" + game.Rider.LastJumpHeight + "]");
                        Check(game.Skills.SuccessfulSpins == 1 && game.Skills.Switch, "180 scores and swaps the leading foot");
                        started = Time.time; stage = 302; break;
                    case 302:
                        MeasureTurn(game.Rider);
                        if (elapsed < .9f) break;
                        Check(turnTravel > 170f && turnTravel < 190f, "A released half-turn lands without a second board turn [" + turnTravel + "]");
                        Check(signedTurnTravel > -190f && signedTurnTravel < -170f,
                            "Brief left input and landing alignment produce a leftward 180 [" + signedTurnTravel + "]");
                        Check(largestHeadYaw > 100f, "Head and upper body rotate with the board in the air [max head yaw=" + largestHeadYaw + "]");
                        float expectedRecovery = previousBodyYaw - landingEntryYaw;
                        Check(landingBodyTravel * landingEntryYaw < 0f && Mathf.Abs(landingBodyTravel - expectedRecovery) < 8f,
                            "The torso returns toward travel from the side it faced before the stance change [" + landingBodyTravel
                            + ", expected " + expectedRecovery + "]");
                        CheckFreestyleLeadFoot(game.Rider, false);
                        CheckDownhillFacing(game.Rider);
                        var landedRig = game.Rider.GetComponentInChildren<FreestyleRiderRig>();
                        Check(LandingRules.AxisError(landedRig.Board.right, game.Rider.Velocity, game.Rider.GroundNormal) < 5f,
                            "The landed snowboard follows the actual travel axis");
                        CheckParallelBoots(game.Rider);
                        started = Time.time; stage = 31; break;
                    case 31:
                        if (!game.Finished && elapsed < 240) break;
                        Check(game.Finished, "Complete freestyle route [z=" + game.Rider.transform.position.z
                            + " x=" + game.Rider.transform.position.x + " speed=" + game.Rider.Speed
                            + " resets=" + game.Respawns + " time=" + game.RaceTime + "]");
                        Check(game.Skills.Score >= 100, "Freestyle score persists to finish");
                        End(true, "Freestyle course, Method Air and finish smoke complete"); break;
                }
            }
            catch (Exception e) { End(false, e.ToString()); }
        }
        static void VerifyRules(PrototypeGame game)
        {
            var course = new CourseProgress();
            float y = PrototypeGame.Height(60) + 1;
            course.Advance(new Vector3(-4, y, 59), new Vector3(-4, y, 61));
            Check(course.Passed == 1, "Swept gate crossing");
            course.Advance(new Vector3(-4, y, 61), new Vector3(-4, y, 59));
            course.Advance(new Vector3(-4, y, 59), new Vector3(-4, y, 61));
            Check(course.Passed == 1 && course.Missed == 0, "Gate rewind and recross cannot duplicate");
            course.Advance(new Vector3(-10, y, 61), new Vector3(-10, y, 180));
            Check(course.Next == 3 && course.Missed == 2 && course.Penalty == 6, "Multiple skipped gates accrue penalty");
            course.Reset(); Check(course.Next == 0 && course.Results[0] == 0, "Gate reset clears results");
            Check(LandingRules.Evaluate(20, 25, 7, false) == LandingGrade.Good, "Inclusive good landing thresholds");
            Check(LandingRules.Evaluate(61, 0, 0, false) == LandingGrade.Fall, "Sideways landing fails");
            Check(LandingRules.Evaluate(0, 0, 12, false) == LandingGrade.Fall, "High impact landing fails");
            Check(LandingRules.Evaluate(0, 0, 2, true) == LandingGrade.Stumble, "Unreleased grab stumbles");
            Check(LandingRules.AxisError(Vector3.back, Vector3.forward, Vector3.up) < .01f, "Switch axis counts as aligned");
            var dummy = new GameObject("Skill rule verification");
            var skills = dummy.AddComponent<TrickController>(); skills.Game = game;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                for (int i = 0; i < 40; i++) skills.Step(.02f, false, Vector3.forward, Vector3.up, Vector3.forward * 8, 0, 1, true, true);
                for (int i = 0; i < 20; i++) skills.Step(.02f, true, Vector3.forward, Vector3.up, Vector3.forward * 8, 2, 0, false, false);
                Check(skills.SuccessfulSpins == attempt + 1 && skills.Switch == (attempt == 0), "One spin per air session, switch parity " + attempt);
            }
            skills.ResetRun();
            for (int i = 0; i < 20; i++) skills.Step(.02f, false, Vector3.forward, Vector3.up, Vector3.forward * 8, 0, 0, i == 0, true);
            for (int i = 0; i < 10; i++) skills.Step(.02f, false, Vector3.forward, Vector3.up, Vector3.forward * 8, 0, 0, false, false);
            skills.Step(.02f, true, Vector3.forward, Vector3.up, Vector3.forward * 8, 2, 0, false, false);
            Check(skills.SuccessfulGrabs == 0, "Contact alone does not confirm trick");
            skills.Cancel(false);
            for (int i = 0; i < 20; i++) skills.Step(.02f, true, Vector3.forward, Vector3.up, Vector3.forward * 8, 2, 0, false, false);
            Check(skills.SuccessfulGrabs == 0, "Cancel pending landing prevents score");
            skills.Step(.02f, false, Vector3.forward, Vector3.up, Vector3.forward * 8, 0, 0, true, true);
            skills.ReleaseGrab();
            for (int i = 0; i < 10; i++) skills.Step(.02f, false, Vector3.forward, Vector3.up, Vector3.forward * 8, 0, 0, false, true);
            Check(!skills.Holding, "Pause release cannot be overridden by a still-held key");
            UnityEngine.Object.Destroy(dummy);
        }
        static Bounds SnowboardBounds(SnowboardMotor rider)
        {
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            if (!rig)
            {
                var board = Array.Find(rider.GetComponentsInChildren<Renderer>(), renderer => renderer.name.Contains("Board"));
                Check(board != null, "Authored snowboard is present");
                return board.bounds;
            }

            var skin = rig.GetComponentInChildren<SkinnedMeshRenderer>();
            var points = new FreestyleRiderArtPipeline.BoardGeometry(skin).Points();
            Check(points.Length > 0, "Authored snowboard is present");
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var point in points) bounds.Encapsulate(point);
            return bounds;
        }

        static Quaternion CarveSpinePose(SnowboardMotor rider)
        {
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            return Quaternion.Inverse(rig.transform.rotation) * rig.Spine.rotation;
        }

        static void CheckFreestyleLeadFoot(SnowboardMotor rider, bool rightFootLeads)
        {
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            Check(rig.Mirrored == rightFootLeads && !rig.BlendingStance && Mathf.Abs(rig.UpperBodyYaw) < .1f,
                "Turn finishes in the authored stance without a persistent hip correction");
            // Reflection reverses model handedness while keeping the source bone names.
            float lead = Vector3.Dot(rig.LeftFoot.position - rig.RightFoot.position, Vector3.forward);
            float visibleLead = rig.Mirrored ? lead : -lead;
            Check(rightFootLeads ? visibleLead > .2f : visibleLead < -.2f,
                rightFootLeads ? "Right foot leads" : "Left foot leads");
        }

        static void CheckGroundSwitchFacing(SnowboardMotor rider)
        {
            Check(!rider.Skills.Switch, "Ground switch does not count as an aerial spin");
            CheckDownhillFacing(rider);
        }

        static void CheckDownhillFacing(SnowboardMotor rider)
        {
            var head = Array.Find(rider.GetComponentsInChildren<Transform>(), bone => bone.name == "Bip001 Head");
            Vector3 direction = Vector3.ProjectOnPlane(head.TransformDirection(HeadAxis(rider)), Vector3.up).normalized;
            Check(!rider.Skills.SettlingStance &&
                Mathf.Abs(Mathf.DeltaAngle(rider.Skills.VisualYaw + rider.Skills.UpperBodyYaw, 0f)) < .01f &&
                Vector3.Dot(direction, Vector3.forward) > .8f,
                "Upper body faces downhill after the turn [dot=" + Vector3.Dot(direction, Vector3.forward) + "]");
        }

        static void BeginTurnMeasurement(SnowboardMotor rider)
        {
            turnTravel = 0f;
            signedTurnTravel = 0f;
            stanceStartHipHeight = HipHeight(rider);
            windupDrop = 0f;
            largestHeadYaw = 0f;
            landingBodyTravel = 0f;
            turnEntryMirrored = rider.GetComponentInChildren<FreestyleRiderRig>().Mirrored;
            wasGroundSwitching = false;
            footAxisTravel = largestFootAxisStep = 0f;
            previousFootAxisAngle = FootAxisAngle(rider);
            previousTurnAngle = rider.Visual.eulerAngles.y;
        }

        static void MeasureTurn(SnowboardMotor rider)
        {
            float angle = rider.Visual.eulerAngles.y;
            turnTravel += Mathf.Abs(Mathf.DeltaAngle(previousTurnAngle, angle));
            signedTurnTravel += Mathf.DeltaAngle(previousTurnAngle, angle);
            previousTurnAngle = angle;
            float footAngle = FootAxisAngle(rider);
            float footStep = Mathf.Abs(Mathf.DeltaAngle(previousFootAxisAngle, footAngle));
            footAxisTravel += footStep;
            largestFootAxisStep = Mathf.Max(largestFootAxisStep, footStep);
            previousFootAxisAngle = footAngle;
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            if (stage == 220 || stage == 221 || stage == 222)
            {
                var animator = rider.GetComponentInChildren<Animator>();
                Check(!animator.GetCurrentAnimatorStateInfo(0).IsName("Land") &&
                    (!animator.IsInTransition(0) || !animator.GetNextAnimatorStateInfo(0).IsName("Land")),
                    "Ground stance change never appends a second landing crouch");
                if (rider.Skills.TurningStance)
                    windupDrop = Mathf.Max(windupDrop, stanceStartHipHeight - HipHeight(rider));
            }
            if (rider.Skills.AirSpinning)
                Check(Mathf.Abs(rig.UpperBodyYaw) < .1f, "Air spin and landing alignment rotate the torso with the board");
            else
                Check(Mathf.Abs(Mathf.DeltaAngle(rider.VisualTrickYaw - rig.StanceYaw + rig.UpperBodyYaw, 0f)) < .1f,
                    "Upper body counters the rendered ground turn in the same frame");
            if (rider.Skills.TurningStance)
            {
                float from = rider.Skills.RightFootForward ? 0f : 180f;
                float progress = Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(from, rider.VisualTrickYaw)) / 175f);
                Check(Mathf.Abs(progress - rig.StanceBlendProgress) < .035f,
                    "Body pose and snowboard share the same turn progress");
            }
            var head = Array.Find(rider.GetComponentsInChildren<Transform>(), bone => bone.name == "Bip001 Head");
            Quaternion headRotation = Quaternion.Inverse(rider.transform.rotation) * head.rotation;
            if (wasGroundSwitching && !rider.Skills.GroundSwitching && rider.Skills.SettlingStance)
                Check(Quaternion.Angle(previousHeadRotation, headRotation) < 4f,
                    "Head stays continuous as the ground switch returns to riding");
            previousHeadRotation = headRotation;
            wasGroundSwitching = rider.Skills.GroundSwitching;
            Vector3 gaze = Vector3.ProjectOnPlane(head.TransformDirection(HeadAxis(rider)), Vector3.up);
            largestHeadYaw = Mathf.Max(largestHeadYaw, Vector3.Angle(Vector3.forward, gaze));
            if (stage == 30 || stage == 302)
            {
                Vector3 up = rider.Visual.up;
                var leftShoulder = Array.Find(rig.GetComponentsInChildren<Transform>(), bone => bone.name == "Bip001 L UpperArm");
                var rightShoulder = Array.Find(rig.GetComponentsInChildren<Transform>(), bone => bone.name == "Bip001 R UpperArm");
                Vector3 chest = Vector3.Cross(rightShoulder.position - leftShoulder.position, up);
                if (rig.Mirrored) chest = -chest;
                float bodyYaw = Vector3.SignedAngle(rider.TravelForward, chest, up);
                if (rig.Mirrored == turnEntryMirrored) landingEntryYaw = bodyYaw;
                else landingBodyTravel += Mathf.DeltaAngle(previousBodyYaw, bodyYaw);
                previousBodyYaw = bodyYaw;
            }
        }

        static Vector3 HeadAxis(SnowboardMotor rider)
        {
            return rider.GetComponentInChildren<FreestyleRiderRig>().Mirrored ? headFacingAxis
                : new Vector3(-headFacingAxis.x, headFacingAxis.y, headFacingAxis.z);
        }

        static float FootAxisAngle(SnowboardMotor rider)
        {
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            Vector3 axis = (rig.LeftFoot.position - rig.RightFoot.position) * (rig.Mirrored ? 1f : -1f);
            return Mathf.Atan2(axis.x, axis.z) * Mathf.Rad2Deg;
        }

        static float HipHeight(SnowboardMotor rider)
        {
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            return Vector3.Dot(rig.Hips.position - (rig.LeftFoot.position + rig.RightFoot.position) * .5f, rig.transform.up);
        }

        static float KneeAngle(Transform thigh, Transform calf, Transform foot) =>
            Vector3.Angle(thigh.position - calf.position, foot.position - calf.position);

        static void CheckParallelBoots(SnowboardMotor rider)
        {
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            Vector3 normal = rig.Board.up;
            var left = Vector3.ProjectOnPlane(rig.LeftFoot.TransformDirection(new Vector3(0f, .99393f, -.11005f)), normal);
            var right = Vector3.ProjectOnPlane(rig.RightFoot.TransformDirection(new Vector3(0f, .99559f, .09386f)), normal);
            Check(left.sqrMagnitude > .25f && right.sqrMagnitude > .25f && Vector3.Angle(left, right) < 1f,
                "Boot toe headings are parallel on the board [" + Vector3.Angle(left, right) + " deg]");
        }


        static void CheckFreestyleFraming(SnowboardMotor rider)
        {
            var camera = UnityEngine.Object.FindObjectOfType<FollowCamera>().GetComponent<Camera>();
            var rig = rider.GetComponentInChildren<FreestyleRiderRig>();
            var head = Array.Find(rig.GetComponentsInChildren<Transform>(), bone => bone.name == "Bip001 Head");
            Vector3 top = camera.WorldToViewportPoint(head.position);
            Vector3 bottom = camera.WorldToViewportPoint(rig.Board.position);
            Check(top.z > 0 && bottom.y > .1f && top.y < .85f && top.y - bottom.y > .12f,
                "At top speed the rider fills a readable part of the view [height=" + (top.y - bottom.y) + "]");
        }

        static void VerifyFreestyle(PrototypeGame game)
        {
            Check(LandingRules.Evaluate(0, 0, 40, false, freestyle: true) == LandingGrade.Stumble,
                "A hard freestyle landing loses speed without a fall");
            Check(LandingRules.Evaluate(0, 0, 2, true, freestyle: true) == LandingGrade.Fall,
                "An unreleased grab causes a fall even on a soft, aligned landing");
            float averageGrade = (game.HeightAt(0f) - game.HeightAt(PrototypeGame.FreestyleFinishZ))
                / PrototypeGame.FreestyleFinishZ;
            Check(Mathf.Abs(averageGrade - .36f) < .005f, "Freestyle course descends at the intended average grade");
            Check(game.EnableSkills && game.Course == null && game.Skills != null, "Freestyle uses tricks without timed gates");
            var joystick = game.GetComponentInChildren<PrototypeJoystick>();
            Check(joystick != null && joystick.Base != null && joystick.Thumb != null && !joystick.Base.gameObject.activeSelf,
                "Freestyle HUD has a hidden floating joystick ready for touch");
            Check(SnowContactEffects.PowderDepth(0f) == 0f && SnowContactEffects.PowderDepth(26f) > 0f &&
                SnowContactEffects.PowderDepth(-35f) == 1f && SnowContactEffects.PowderDepth(35f) == 1f,
                "Both shoulders graduate from packed snow to deep powder");
            Check(SnowboardMotor.FreestyleSpeedTarget(0f, 0f) == 12f &&
                SnowboardMotor.FreestyleSpeedTarget(.5f, 0f) == 20f &&
                SnowboardMotor.FreestyleSpeedTarget(1f, 0f) == 32f, "Straight riding targets are 12/20/32 m/s");
            Check(Mathf.Approximately(SnowboardMotor.FreestyleJumpHeight(0, false), .6f) &&
                Mathf.Approximately(SnowboardMotor.FreestyleJumpHeight(2, false), 1.2f) &&
                Mathf.Approximately(SnowboardMotor.FreestyleJumpHeight(3, false), 1.8f), "Flat jump targets are 0.6/1.2/1.8 m");
            Check(Mathf.Approximately(SnowboardMotor.FreestyleJumpHeight(0, true), 1.2f) &&
                Mathf.Approximately(SnowboardMotor.FreestyleJumpHeight(2, true), 2.4f) &&
                Mathf.Approximately(SnowboardMotor.FreestyleJumpHeight(3, true), 3.6f), "Ramp jump targets are 1.2/2.4/3.6 m");
            Check(Mathf.Approximately(SnowboardMotor.FreestyleSpeedTarget(1f, .21f), 25.6f) &&
                Mathf.Approximately(SnowboardMotor.FreestyleSpeedTarget(1f, .55f), 22.4f) &&
                Mathf.Approximately(SnowboardMotor.FreestyleSpeedTarget(1f, 1f), 16f), "Light/medium/heavy carve targets reduce speed 20/30/50 percent");
            var dummy = new GameObject("Freestyle combo check");
            var skills = dummy.AddComponent<TrickController>();
            skills.Game = game;
            skills.Freestyle = true;
            VerifyAirSteering(skills);
            for (int frame = 0; frame < 52; frame++)
                skills.Step(.02f, false, Vector3.forward, Vector3.up, Vector3.forward * 12f, 0f, 0f,
                    frame == 0, false, frame == 22);
            Check(skills.Score == 0, "A tap into a spin earns no score before landing");
            for (int frame = 0; frame < 12; frame++)
                skills.Step(.02f, true, Vector3.forward, Vector3.up, Vector3.forward * 12f, 4f, 0f, false, false);
            Check(skills.SuccessfulGrabs == 1 && skills.SuccessfulSpins == 1 && skills.Score == 260 && skills.Switch,
                "A tapped Method and 180 score as a two-trick combo on a stable landing");
            skills.ResetRun();
            foreach (float direction in new[] { -1f, 1f })
            {
                float fromYaw = skills.VisualYaw;
                bool fromFoot = skills.RightFootForward;
                float expectedDirection = fromFoot ? 1f : -1f;
                skills.Step(.02f, true, Vector3.forward, Vector3.up, Vector3.forward * 12f, 0f,
                    direction, false, false, true, true);
                Check((skills.VisualYaw - fromYaw) * expectedDirection > 0f,
                    "Ground Q starts rotating on the input step in both stances");
                for (int frame = 0; frame < 75; frame++)
                {
                    skills.Step(.02f, true, Vector3.forward, Vector3.up, Vector3.forward * 12f, 0f,
                        direction, false, false);
                    Check(Mathf.Abs(skills.VisualYaw - fromYaw) <= 180.01f,
                        "Stance recovery never adds a second board half-turn");
                    Check(Mathf.Abs(skills.VisualYaw + skills.UpperBodyYaw) < .01f,
                        "Upper body counters both spin directions throughout the motion");
                }
                Check(skills.RightFootForward != fromFoot && !skills.SettlingStance &&
                    Mathf.Abs(skills.VisualYaw - fromYaw - expectedDirection * 180f) < .01f &&
                    Mathf.Abs(Mathf.DeltaAngle(skills.VisualYaw + skills.UpperBodyYaw, 0f)) < .01f,
                    "Stance selects the turn direction even when steering points the other way");
            }
            skills.RestoreStance(false, false);
            Check(skills.VisualYaw == 180f && skills.UpperBodyYaw == -180f && !skills.RightFootForward,
                "Checkpoint restores the board and upper body stance together");
            skills.ResetRun();
            Check(skills.VisualYaw == 0f && skills.UpperBodyYaw == 0f && skills.RightFootForward,
                "Restart clears both the board turn and torso adjustment");
            UnityEngine.Object.Destroy(dummy);
            for (int i = 0; i < PrototypeGame.FreestyleJumpZ.Length; i++)
            {
                float z = PrototypeGame.FreestyleJumpZ[i];
                Check(game.HeightAt(0, z) - game.HeightAt(25, z) > 3, "Center jump and safe bypass " + (i + 1));
                Check(game.JumpIndexAt(0, z) == i + 1 && game.JumpIndexAt(25, z) == 0, "Jump lane detection " + (i + 1));
            }
            var animator = game.Rider.GetComponentInChildren<Animator>();
            Check(animator && game.Rider.GetComponentInChildren<FreestyleRiderRig>() && !animator.applyRootMotion,
                "Freestyle rig loaded with gameplay-controlled movement");
            foreach (string state in new[] { "Ride", "GroundSwitch", "Takeoff", "Air", "MethodEnter", "MethodHold", "MethodRelease", "Land", "Stumble", "Fall" })
                Check(animator.HasState(0, Animator.StringToHash("Base Layer." + state)), state + " state is playable");
        }

        static void VerifyAirSteering(TrickController skills)
        {
            float originalSpeed = skills.Settings.airSpinSpeed;
            skills.Settings.airSpinSpeed = 360f;
            foreach (bool rightFoot in new[] { true, false })
            foreach (float direction in new[] { -1f, 1f })
            {
                skills.ResetRun(); skills.RestoreStance(false, rightFoot);
                float yaw = skills.VisualYaw;
                for (int frame = 0; frame < 4; frame++)
                    AirStep(direction, jumped: frame == 0);
                Check(Mathf.Abs(skills.VisualYaw - yaw - direction * 36f) < .01f,
                    "Holding air steering integrates its configured rotation speed from takeoff");
                for (int frame = 0; frame < 4; frame++)
                    AirStep(0f);
                Check(Mathf.Abs(skills.VisualYaw - yaw - direction * 36f) < .01f,
                    "Releasing air steering holds the current angle");
                AirStep(-direction);
                Check(Mathf.Abs(skills.VisualYaw - yaw - direction * 27f) < .01f,
                    "Reversing air steering immediately reverses the turn");
                for (int frame = 0; frame < 36; frame++)
                    AirStep(direction);
                Check(Mathf.Abs(skills.VisualYaw - yaw - direction * 351f) < .01f,
                    "Holding air steering continues past 180 degrees in either stance and direction");
                TouchDown(-direction * 8f);
                Check(skills.AligningLanding && LandingAngleError() > 0f && LandingAngleError() < 17f,
                    "Touchdown closes a small angle to the travel direction without snapping");
                for (int frame = 0; frame < 14; frame++)
                    TouchDown(0f);
                Check(!skills.Active && skills.RightFootForward == rightFoot && !skills.Switch &&
                    LandingAngleError() < .01f && skills.SuccessfulSpins == 1 && skills.Score == 160,
                    "A near-360 landing aligns with travel and keeps its leading foot");

                skills.ResetRun(); skills.RestoreStance(false, rightFoot);
                for (int frame = 0; frame < 59; frame++)
                    AirStep(direction, jumped: frame == 0);
                for (int frame = 0; frame < 15; frame++)
                    TouchDown(0f);
                Check(!skills.Active && skills.RightFootForward != rightFoot && skills.Switch &&
                    LandingAngleError() < .01f && skills.SuccessfulSpins == 1 && skills.Score == 240,
                    "A near-540 landing aligns with travel and uses the opposite leading foot");
            }

            var clips = new[] { AirTrick.NoseGrab, AirTrick.TailGrab, AirTrick.IndyAir, AirTrick.Melon,
                AirTrick.BackFlip, AirTrick.Frontflip };
            foreach (AirTrick clip in clips)
            foreach (bool turnFirst in new[] { false, true })
            {
                skills.ResetRun();
                float direction = turnFirst ? -1f : 1f;
                if (turnFirst) AirStep(direction, jumped: true);
                AirStep(0f, jumped: !turnFirst, action: clip, holdClip: true);
                for (int frame = turnFirst ? 1 : 0; frame < 20; frame++)
                    AirStep(direction, holdClip: true);
                Check(skills.Trick == clip && skills.PerformingClip && skills.AirSpinning &&
                    Mathf.Abs(skills.VisualYaw - direction * 180f) < .01f,
                    clip + (turnFirst ? " starts during a manual turn" : " keeps playing when manual steering starts"));

                for (int frame = 0; frame < 55; frame++) AirStep(0f);
                for (int frame = 0; frame < 15; frame++) TouchDown(0f);
                int clipScore = clip == AirTrick.BackFlip || clip == AirTrick.Frontflip ? 200 : 100;
                Check(!skills.Active && skills.SuccessfulSpins == 1 && skills.Score == clipScore + 160,
                    clip + " scores together with the manual turn after landing");
            }
            skills.ResetRun();
            skills.Settings.airSpinSpeed = originalSpeed;

            void AirStep(float direction, bool jumped = false, AirTrick action = AirTrick.None, bool holdClip = false) =>
                skills.Step(.025f, false, Vector3.forward, Vector3.up, Vector3.forward * 12f, 0f,
                    direction, false, false, jumped: jumped, airAction: action, noseHeld: holdClip, indyButtonHeld: holdClip);
            void TouchDown(float headingOffset) =>
                skills.Step(.02f, true, Vector3.forward, Vector3.up, Vector3.forward * 12f, 4f,
                    0f, false, false, landingHeadingOffset: headingOffset);
            float LandingAngleError() => LandingRules.AxisError(
                Quaternion.AngleAxis(skills.VisualYaw, Vector3.up) * Vector3.forward, Vector3.forward, Vector3.up);
        }
        static void End(bool success, string message)
        {
            SessionState.SetBool(Key, false);
            Directory.CreateDirectory("TestResults");
            File.WriteAllText(freestyleMode ? "TestResults/freestyle-smoke.txt" : skillsMode ? "TestResults/m1-smoke.txt" : "TestResults/m0-smoke.txt", results + (success ? "SUCCESS " : "FAIL ") + message);
            Debug.Log((freestyleMode ? "FREESTYLE_" : skillsMode ? "M1_" : "M0_") + (success ? "SMOKE_OK " : "SMOKE_FAILED ") + message);
            Time.captureDeltaTime = 0; Time.timeScale = 1;
            EditorApplication.Exit(success ? 0 : 1);
        }
    }
}
