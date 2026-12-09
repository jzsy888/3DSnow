using UnityEngine;

namespace SnowGame.Prototype
{
    public enum LandingGrade { Good, Stumble, Fall }
    public enum AirTrick { None, Grab, Spin180, NoseGrab, BackFlip, TailGrab, IndyAir, Melon, Frontflip }

    [System.Serializable]
    public sealed class TrickSettings
    {
        public float spinDuration = .38f;
        [Min(0f)] public float airSpinSpeed = 480f;
        public float grabMinimum = .25f;
        public float grabReleaseTime = .15f;
        public float stableTime = .2f;
    }

    public static class LandingRules
    {
        public static LandingGrade Evaluate(float axisError, float tiltError, float impact, bool holding,
            float goodImpact = 7, bool freestyle = false)
        {
            if (axisError > 60 || tiltError > 55 || (freestyle ? holding : impact > 11f)) return LandingGrade.Fall;
            if (axisError <= 20 && tiltError <= 25 && impact <= goodImpact && !holding) return LandingGrade.Good;
            return LandingGrade.Stumble;
        }
        public static float AxisError(Vector3 board, Vector3 velocity, Vector3 normal)
        {
            float angle = Vector3.Angle(Vector3.ProjectOnPlane(board, normal), Vector3.ProjectOnPlane(velocity, normal));
            return Mathf.Min(angle, 180 - angle);
        }
    }

    public sealed class TrickController : MonoBehaviour
    {
        public const float GroundSwitchDuration = 1.12f;
        public const float GroundSwitchWindup = .28f;
        public const float GroundSwitchTurnEnd = .78f;
        public const float GroundSwitchRecoveryStart = .9f;
        const float StanceSettleDuration = .28f;
        const float LandingAlignmentSpeed = 360f;
        public TrickSettings Settings = new TrickSettings();
        public PrototypeGame Game;
        public bool Freestyle;
        public Transform GrabArm;
        public bool Switch { get; private set; }
        public bool GroundSwitching { get; private set; }
        public bool GroundSwitchRecovering => GroundSwitching && groundSwitchElapsed >= GroundSwitchRecoveryStart;
        public bool RightFootForward { get; private set; } = true;
        public bool SettlingStance { get; private set; }
        public int LandingTurnDirection { get; private set; }
        public bool Active { get; private set; }
        public AirTrick Trick { get; private set; }
        public int SuccessfulGrabs { get; private set; }
        public int SuccessfulSpins { get; private set; }
        public int GoodLandings { get; private set; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int BestCombo { get; private set; }
        public int TutorialLandings { get { return (rampOne ? 1 : 0) + (rampTwo ? 1 : 0); } }
        // Ground stance changes keep the gaze downhill. Aerial spins rotate the entire rider.
        public float VisualYaw => (Freestyle ? stanceYaw : (Switch ? 180f : 0f)) + spin;
        public bool AirSpinning => Freestyle && Active && (manualSpin || spinElapsed > 0f);
        public bool AligningLanding => AirSpinning && touched;
        public float UpperBodyYaw => Freestyle && !AirSpinning ? -VisualYaw : 0f;
        public bool TurningStance => Freestyle && GroundSwitching && Mathf.Abs(spin) > .001f;
        public bool TargetRightFootForward => TurningStance ? !RightFootForward : RightFootForward;
        public int SpinDirection { get { return spinDirection; } }
        // Return along the opposite arc when switching back to the starting stance.
        int StanceTurnDirection => RightFootForward ? 1 : -1;
        public bool Holding { get { return Active && Trick == AirTrick.Grab && release < Settings.grabReleaseTime; } }
        public bool Grabbing => Active && Trick == AirTrick.Grab && release == 0;
        public string Feedback { get; private set; } = "SPACE: JUMP   E: GRAB   Q: 180";
        float airTime, grabTime, release, spin, spinElapsed, stable;
        AirTrickDefinition clipTrick;
        public bool PerformingClip => clipTrick != null;
        public float ClipTime { get; private set; }
        // Nose Grab frames 21–33 reach the tip; frame 41 opens the grip.
        const float NoseStart = 20f / 30f;
        const float NoseHoldTime = 32f / 30f - NoseStart;
        const float NoseReleaseTime = 40f / 30f - NoseStart;
        const float NoseReachRate = NoseHoldTime / .12f;
        // Indy Air's grab remains planted between the hold and release keys.
        const float IndyHold = 28f / 59f;
        const float IndyRelease = 36f / 59f;
        const float IndyReachSeconds = .18f;
        public float ClipDuration { get; private set; }
        bool noseReleased, noseCaught, indyHeld;

        float AdvanceNose(float dt)
        {
            if (!noseReleased)
            {
                float next = ClipTime + dt * NoseReachRate;
                return next >= NoseHoldTime - .000001f ? NoseHoldTime : next;
            }
            return noseCaught ? ClipTime + dt : Mathf.Max(0f, ClipTime - dt * NoseReachRate);
        }

        public float NoseSampleTime(float fractionalTick) => NoseStart + AdvanceNose(fractionalTick);

        float AdvanceIndy(float dt)
        {
            float hold = ClipDuration * IndyHold;
            if (ClipTime < hold)
                return Mathf.Min(hold, ClipTime + dt * hold / IndyReachSeconds);
            if (indyHeld && ClipTime == hold) return hold;
            return Mathf.Max(ClipTime, ClipDuration * IndyRelease) + dt;
        }

        public float IndySampleProgress(float fractionalTick) => AdvanceIndy(fractionalTick) / ClipDuration;

        public bool TryStartClip(AirTrick action)
        {
            if (!Freestyle || !Active || touched || Trick != AirTrick.None)
                return false;
            var definition = AirTrickLibrary.Find(action);
            if (definition?.Model == null) return false;
            Trick = action;
            clipTrick = definition;
            ClipTime = 0f;
            // Blender retains the 30 fps reference timeline. Fit the playable
            // motion to the charge so it can finish on the smaller hops as well.
            float charge = Mathf.InverseLerp(.6f, 3.6f, Game.Rider.LastJumpHeight);
            ClipDuration = action == AirTrick.NoseGrab ? 56f / 30f - NoseStart
                : action == AirTrick.BackFlip ? 1f : Mathf.Lerp(.60f, 1.02f, charge);
            noseReleased = noseCaught = indyHeld = false;
            Feedback = definition.Name;
            return true;
        }
        float lastGrabPressInAir;
        float comboUntil;
        float groundSwitchElapsed;
        float stanceSettleElapsed;
        float stanceYaw;
        float landingYaw;
        int landedHalfTurns;
        bool touched, spoiled, rampOne, rampTwo;
        bool attemptedGrab, manualSpin, launched;
        int spinDirection, ramp;
        Vector3 takeoffDirection;

        public void Step(float dt, bool grounded, Vector3 forward, Vector3 normal, Vector3 velocity, float impact, float steer, bool pressed, bool held, bool spinPressed = false, bool allowGroundSwitch = false, bool jumped = false, float landingHeadingOffset = 0f, AirTrick airAction = AirTrick.None, bool noseHeld = false, bool indyButtonHeld = false)
        {
            if (Freestyle && Combo > 0 && Time.time > comboUntil) Combo = 0;
            if (SettlingStance) AdvanceStanceSettle(dt);
            if (Freestyle && grounded && !Active && !GroundSwitching && !SettlingStance && allowGroundSwitch && spinPressed)
            {
                GroundSwitching = true;
                groundSwitchElapsed = 0f;
                spinDirection = StanceTurnDirection;
                Feedback = "CHANGING STANCE";
            }
            if (GroundSwitching)
            {
                if (!grounded) Cancel(Switch);
                else
                {
                    groundSwitchElapsed += dt;
                    float turn = Mathf.Clamp01(groundSwitchElapsed / GroundSwitchTurnEnd);
                    spin = SpinYaw(turn);
                    if (groundSwitchElapsed >= GroundSwitchDuration)
                    {
                        GroundSwitching = false;
                        CompleteStanceTurn();
                        Feedback = RightFootForward ? "RIGHT FOOT FORWARD" : "LEFT FOOT FORWARD";
                    }
                    return;
                }
            }
            if (!Active && !grounded)
            {
                Active = true; airTime = grabTime = spin = spinElapsed = stable = 0;
                release = Settings.grabReleaseTime;
                lastGrabPressInAir = float.NegativeInfinity;
                touched = spoiled = attemptedGrab = manualSpin = launched = false; Trick = AirTrick.None;
                landedHalfTurns = 0;
                takeoffDirection = forward;
                float z = transform.position.z;
                ramp = Freestyle ? Game.JumpIndexAt(transform.position.x, z) : Mathf.Abs(z - 220) < 18 ? 1 : Mathf.Abs(z - 420) < 18 ? 2 : 0;
            }
            if (!Active) return; // Grounded presses are consumed, never buffered into the next jump.
            if (!grounded) stable = 0f;
            if (!grounded && !touched)
            {
                airTime += dt;
                launched |= jumped;
                float spinDuration = SpinDuration;
                TryStartClip(airAction);
                if (pressed && !PerformingClip) lastGrabPressInAir = airTime;
                if (Trick == AirTrick.NoseGrab)
                {
                    if (!noseHeld && !noseReleased)
                    {
                        noseReleased = true;
                        // Early release retraces the reach, avoiding a jump to a closed hand.
                        if (noseCaught) ClipTime = NoseReleaseTime;
                    }
                    ClipTime = AdvanceNose(dt);
                    noseCaught |= !noseReleased && ClipTime >= NoseHoldTime;
                    if (noseReleased && !noseCaught && ClipTime <= 0f)
                    {
                        Trick = AirTrick.None;
                        clipTrick = null;
                    }
                }
                else if (Trick == AirTrick.IndyAir)
                {
                    indyHeld = indyButtonHeld;
                    ClipTime = AdvanceIndy(dt);
                }
                else if (PerformingClip) ClipTime += dt;
                bool ready = Trick == AirTrick.None || (Freestyle && !PerformingClip &&
                    (Trick == AirTrick.Grab ? !Holding : spinElapsed >= spinDuration));
                // Manual yaw layers onto the current animation. Ignore brief losses of contact on uneven snow.
                float manualDelta = Freestyle && (launched || airTime >= .095f)
                    ? steer * Mathf.Max(0f, Settings.airSpinSpeed) * dt : 0f;
                if (manualDelta != 0f)
                {
                    if (Trick == AirTrick.Spin180) Trick = AirTrick.None;
                    if (!manualSpin && Trick == AirTrick.None) Feedback = "AIR SPIN";
                    manualSpin = true;
                    spin += manualDelta;
                }
                if (ready && spinPressed && !manualSpin && spinElapsed == 0f)
                {
                    Trick = AirTrick.Spin180;
                    spinDirection = Freestyle && Mathf.Abs(steer) <= .2f ? StanceTurnDirection : steer < -.2f ? -1 : 1;
                    Feedback = "180 - finish rotation before landing";
                }
                else if (ready && pressed)
                {
                    if (!attemptedGrab && (Freestyle || Mathf.Abs(steer) <= .2f))
                    {
                        attemptedGrab = true;
                        Trick = AirTrick.Grab;
                        release = 0;
                        Feedback = Freestyle ? "METHOD AIR - release before landing" : "GRAB - release before landing";
                    }
                    else if (!Freestyle && Mathf.Abs(steer) >= .5f)
                    {
                        Trick = AirTrick.Spin180;
                        spinDirection = steer > 0 ? 1 : -1;
                        Feedback = "180 - finish rotation before landing";
                    }
                }
                if (Trick == AirTrick.Spin180)
                {
                    spinElapsed += dt;
                    float progress = Mathf.Clamp01(spinElapsed / spinDuration);
                    spin = SpinYaw(progress);
                }
            }
            // Contact ends the airborne release window; the first grounded tick cannot finish a late release.
            bool unsafeGrab = Freestyle && grounded && !touched &&
                (Holding || (pressed && !PerformingClip) || airTime - lastGrabPressInAir < Settings.grabReleaseTime);
            if (Trick == AirTrick.Grab)
            {
                bool finishTap = Freestyle && grabTime < Settings.grabMinimum;
                if ((held || finishTap) && !touched && release == 0 && (!Freestyle || !grounded)) grabTime += dt;
                else release += dt;
            }
            if (!grounded) return;
            if (!touched)
            {
                touched = true;
                if (airTime < .18f && Trick == AirTrick.None && !AirSpinning && !(launched && unsafeGrab)) { Cancel(Switch); return; }
                if (AirSpinning)
                {
                    // Count only the angle earned in the air. The snow correction selects the leading foot.
                    landedHalfTurns = Mathf.FloorToInt((Mathf.Abs(spin) + 15f) / 180f);
                    spin += landingHeadingOffset;
                    landingYaw = Mathf.Round(VisualYaw / 180f) * 180f;
                }
                Vector3 travel = Vector3.ProjectOnPlane(velocity, normal).magnitude >= 1 ? velocity : takeoffDirection;
                Vector3 board = Quaternion.AngleAxis(VisualYaw, normal) * forward;
                float axis = LandingRules.AxisError(board, travel, normal);
                // During a freestyle spin, the stick commands yaw and no longer represents landing lean.
                float tilt = AirSpinning ? 0f : Mathf.Abs(steer) * (Freestyle ? 35 : 22);
                // A stronger charged jump carries more normal speed even on the intended landing slope.
                float rampAllowance = Freestyle ? Game.Rider.RampLandingAllowance : 0f;
                float goodImpact = Freestyle ? 7f + .5f * Game.Rider.LastJumpHeight + rampAllowance : 7f;
                LandingGrade grade = LandingRules.Evaluate(axis, tilt, impact, Freestyle ? unsafeGrab : Holding, goodImpact, Freestyle);
                if (grade == LandingGrade.Fall)
                {
                    BreakCombo();
                    Feedback = unsafeGrab ? "FALL - release grab earlier"
                        : Freestyle ? string.Format("FALL axis {0:0} tilt {1:0}", axis, tilt)
                        : "FALL - board not aligned";
                    Game.RequestRespawn(false); return;
                }
                if (grade == LandingGrade.Stumble)
                {
                    BreakCombo();
                    spoiled = true; Feedback = Freestyle
                        ? string.Format("STUMBLE axis {0:0} tilt {1:0} impact {2:0.0} holding {3}", axis, tilt, impact, Holding)
                        : "STUMBLE - align board / release grab earlier";
                    Game.Rider.ApplyStumble();
                }
            }
            if (AligningLanding) spin = Mathf.MoveTowards(spin, landingYaw - stanceYaw, LandingAlignmentSpeed * dt);
            stable += dt;
            if (stable < Settings.stableTime || AligningLanding && spin != landingYaw - stanceYaw) return;
            bool align = AligningLanding;
            bool landRightFoot = !align ? RightFootForward : Mathf.RoundToInt(landingYaw / 180f) % 2 == 0;
            bool changedFoot = align && landRightFoot != RightFootForward;
            int landingDirection = changedFoot ? (landingYaw > stanceYaw ? 1 : -1) : 0;
            int halfTurns = Freestyle ? landedHalfTurns : Mathf.Abs(spin) >= 165f ? 1 : 0;
            bool finishedSpin = halfTurns > 0;
            if (Freestyle ? changedFoot : finishedSpin) Switch = !Switch;
            if (!spoiled)
            {
                GoodLandings++;
                if (ramp == 1) rampOne = true;
                if (ramp == 2) rampTwo = true;
                bool finishedGrab = attemptedGrab && grabTime >= Settings.grabMinimum;
                bool finishedClip = PerformingClip && ClipTime + .001f >= ClipDuration;
                int previousScore = Score;
                if (finishedGrab)
                {
                    SuccessfulGrabs++;
                    if (Freestyle) AddScore(100);
                }
                if (finishedClip)
                {
                    if (Trick == AirTrick.TailGrab || Trick == AirTrick.IndyAir || Trick == AirTrick.Melon)
                        SuccessfulGrabs++;
                    AddScore(clipTrick.Score);
                }
                if (finishedSpin)
                {
                    SuccessfulSpins++;
                    if (Freestyle) AddScore(80 * halfTurns);
                }
                int degrees = 180 * halfTurns;
                if (finishedClip)
                {
                    Feedback = clipTrick.Name + (finishedSpin ? " + " + degrees : "") + " +" + (Score - previousScore);
                }
                else if (finishedGrab && finishedSpin) Feedback = "METHOD AIR + " + degrees + "  +" + (Score - previousScore);
                else if (finishedGrab) Feedback = Freestyle ? "METHOD AIR +" + (Score - previousScore) : "GRAB SUCCESS";
                else if (finishedSpin) Feedback = degrees + " SUCCESS / " + (Freestyle
                    ? (landRightFoot ? "RIGHT FOOT FORWARD" : "LEFT FOOT FORWARD") : (Switch ? "SWITCH" : "REGULAR"));
                else if (Trick == AirTrick.IndyAir) Feedback = "INDY AIR - RELEASE BEFORE LANDING";
                else Feedback = "STABLE LANDING";
            }
            Cancel(Switch);
            if (align) SetStance(landRightFoot, changedFoot, landingDirection);
        }

        float SpinDuration => Mathf.Max(.1f, Settings.spinDuration);

        float SpinYaw(float progress) => spinDirection * Mathf.SmoothStep(0f, 180f, progress);

        void CompleteStanceTurn()
        {
            SetStance(!RightFootForward, true);
            spin = 0f;
        }

        void SetStance(bool rightFoot, bool settling, int landingDirection = 0)
        {
            RightFootForward = rightFoot;
            stanceYaw = rightFoot ? 0f : 180f;
            SettlingStance = settling;
            LandingTurnDirection = landingDirection;
            stanceSettleElapsed = 0f;
        }

        void AdvanceStanceSettle(float dt)
        {
            stanceSettleElapsed += dt;
            if (stanceSettleElapsed >= StanceSettleDuration)
            {
                SettlingStance = false;
                LandingTurnDirection = 0;
            }
        }
        public void Cancel(bool stance)
        {
            Switch = stance; Active = GroundSwitching = false; Trick = AirTrick.None; spin = spinElapsed = stable = 0;
            clipTrick = null;
            SettlingStance = manualSpin = launched = false;
            LandingTurnDirection = 0;
            if (GrabArm) { GrabArm.localPosition = new Vector3(-.4f, .2f, 0); GrabArm.localRotation = Quaternion.identity; }
        }
        public void RestoreStance(bool stance, bool rightFootForward)
        {
            Cancel(stance);
            SetStance(rightFootForward, false);
        }
        void AddScore(int baseScore)
        {
            Combo++;
            BestCombo = Mathf.Max(BestCombo, Combo);
            Score += baseScore * Combo;
            comboUntil = Time.time + 6f;
        }
        public void BreakCombo() { Combo = 0; comboUntil = 0; }
        public void ReleaseGrab()
        {
            if (Active && Trick == AirTrick.Grab) release = Mathf.Max(release, .0001f);
        }
        public void ResetRun()
        {
            RestoreStance(false, true); SuccessfulGrabs = SuccessfulSpins = GoodLandings = 0; rampOne = rampTwo = false;
            Score = Combo = BestCombo = 0; comboUntil = 0;
            Feedback = Freestyle ? "RELEASE JUMP   HOLD LEFT / RIGHT TO SPIN" : "SPACE: JUMP   E: GRAB   Q: 180";
        }
        void LateUpdate()
        {
            if (!GrabArm) return;
            GrabArm.localPosition = Vector3.Lerp(GrabArm.localPosition, Holding ? new Vector3(-.22f, -.37f, 0) : new Vector3(-.4f, .2f, 0), 1 - Mathf.Exp(-15 * Time.deltaTime));
            GrabArm.localRotation = Quaternion.Slerp(GrabArm.localRotation, Quaternion.Euler(0, 0, Holding ? -65 : 0), 1 - Mathf.Exp(-15 * Time.deltaTime));
        }
    }
}
