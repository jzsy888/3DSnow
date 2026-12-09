using UnityEngine;

namespace SnowGame.Prototype
{
    [System.Serializable]
    public sealed class MotorSettings
    {
        public float maxSpeed = 20f;
        public float turnRate = 90f;
        public float lateralGrip = 5f;
        public float brakeDrag = 5f;
        public float jumpSpeed = 4.8f;
    }

    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed class SnowboardMotor : MonoBehaviour
    {
        public const float CruiseSpeed = 12f;
        public const float HalfThrottleSpeed = 20f;
        public const float FullThrottleSpeed = 32f;

        public MotorSettings Settings = new MotorSettings();
        public PrototypeInput Input;
        public PrototypeGame Game;
        static readonly int RiderPosition = Shader.PropertyToID("_TimeRideRiderPosition");
        TimeRideCourse Route => Game ? Game.TimeRide : null;
        float SpeedMultiplier => Route ? Route.speedMultiplier : 1f;
        Vector3 RideUp => Route ? Route.Up : Vector3.up;
        public Transform Visual;
        public TrickController Skills;
        public bool Freestyle;
        public bool Running;
        public float ChargeSeconds { get; private set; }
        public string CarveLevel { get; private set; } = "STRAIGHT";
        public float SpeedCap { get; private set; } = 20f;
        public float LastJumpHeight { get; private set; }
        public float RampLandingAllowance { get; private set; }
        public bool Grounded { get; private set; }
        public Vector3 Velocity => body ? body.velocity : Vector3.zero;
        public float Speed { get { return body ? (Freestyle ? Vector3.ProjectOnPlane(body.velocity, Grounded ? GroundNormal : RideUp).magnitude : body.velocity.magnitude) : 0; } }
        public float TravelSpeed { get; private set; }
        public int JumpCount { get; private set; }
        public int LandingCount { get; private set; }
        public bool Stumbling => Time.time < stumbleUntil;
        public bool UsesFreestyleRig { get; set; }
        public float VisualTrickYaw { get; private set; }
        public Vector3 TravelForward { get; private set; } = Vector3.forward;
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        Rigidbody body;
        PhysicMaterial contactMaterial;
        float heading;
        float lastGrounded = -10;
        float jumpUntil = -10;
        float detachUntil;
        float collisionUntil;
        bool hadAir;
        float stumbleUntil;
        float takeoffSpeed;
        float previousAirYaw, currentAirYaw;
        Vector3 previousVelocity;
        Vector3 lastTravelPosition;
        Vector3 visualNormal = Vector3.up;
        Vector3 previousRoutePosition, routePosition;
        Quaternion previousRouteFrame, routeFrame, localBoardRotation;
        float RenderFraction => Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
        public Vector3 RenderPosition => Route ? Vector3.Lerp(previousRoutePosition, routePosition, RenderFraction) : transform.position;
        public Quaternion RenderFrame => Route ? Quaternion.Slerp(previousRouteFrame, routeFrame, RenderFraction) : transform.rotation;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.mass = 75;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var capsule = GetComponent<CapsuleCollider>();
            capsule.height = 1.4f;
            capsule.radius = .3f;
            contactMaterial = new PhysicMaterial("Snowboard friction")
            { dynamicFriction = 0, staticFriction = 0, bounciness = 0, frictionCombine = PhysicMaterialCombine.Minimum };
            capsule.sharedMaterial = contactMaterial;
        }

        void FixedUpdate()
        {
            if (!Running) return;
            if (Route)
            {
                Quaternion previousFrame = Route.Rotation;
                Route.Locate(body.position);
                Quaternion frame = Route.Rotation;
                previousRoutePosition = routePosition;
                routePosition = body.position;
                previousRouteFrame = routeFrame;
                routeFrame = frame;
                if (Grounded) body.velocity = frame * Quaternion.Inverse(previousFrame) * body.velocity;
                body.MoveRotation(frame);
                body.AddForce(-RideUp * Physics.gravity.magnitude, ForceMode.Acceleration);
            }
            if (Freestyle)
            {
                Vector3 position = body.position;
                Vector3 displacement = Vector3.ProjectOnPlane(position - lastTravelPosition, RideUp);
                lastTravelPosition = position;
                float speed = displacement.magnitude / Time.fixedDeltaTime;
                TravelSpeed = Mathf.Lerp(TravelSpeed, speed, 1f - Mathf.Exp(-Time.fixedDeltaTime / .12f));
            }
            bool jumpPressed = Input.ConsumeJump();
            bool jumpReleased = Input.ConsumeJumpRelease();
            if (!Freestyle && jumpPressed) jumpUntil = Time.time + .1f;
            bool hitGround = Physics.SphereCast(body.position, .25f, -RideUp, out var hit,
                1.1f, 1 << 8, QueryTriggerInteraction.Ignore);
            Grounded = hitGround && hit.distance < .62f && Time.time > detachUntil;
            if (Grounded)
            {
                GroundNormal = hit.normal;
                lastGrounded = Time.time;
                takeoffSpeed = Speed;
                if (hadAir) { LandingCount++; hadAir = false; }
            }
            else hadAir = true;

            bool spinLanding = Freestyle && Grounded && Skills && Skills.AirSpinning;
            float steer = spinLanding || Grounded && Skills && Skills.GroundSwitching ? 0f : Input.Steer;
            float turn = Mathf.Abs(steer);
            if (Freestyle)
            {
                CarveLevel = turn < .05f ? "STRAIGHT" : turn < .35f ? "LIGHT" : turn < .7f ? "MEDIUM" : "HEAVY";
                SpeedCap = FreestyleSpeedTarget(Route && Route.Boosting ? 1f : Input.Throttle, turn) * SpeedMultiplier;
                if (Grounded && Input.JumpHeld) ChargeSeconds = Mathf.Min(3f, ChargeSeconds + Time.fixedDeltaTime);
                if (jumpReleased)
                {
                    if (Time.time - lastGrounded <= .1f) jumpUntil = Time.time + .1f;
                    else ChargeSeconds = 0;
                }
            }
            float landingHeadingOffset = 0f;
            if (spinLanding && !Skills.AligningLanding)
            {
                Vector3 travel = Vector3.ProjectOnPlane(body.velocity, GroundNormal);
                if (travel.sqrMagnitude >= 1f && GroundNormal.y > .01f)
                {
                    // Rebase the ride heading onto actual travel without changing the board's yaw at contact.
                    Vector3 oldForward = Vector3.ProjectOnPlane(HeadingForward(), GroundNormal);
                    Vector3 horizontal = travel - GroundNormal * (travel.y / GroundNormal.y);
                    heading = Route ? Vector3.SignedAngle(Route.Forward, Vector3.ProjectOnPlane(travel, RideUp), RideUp)
                        : Mathf.Atan2(horizontal.x, horizontal.z) * Mathf.Rad2Deg;
                    landingHeadingOffset = Vector3.SignedAngle(travel, oldForward, GroundNormal);
                }
            }
            if (!spinLanding && (Grounded || !Freestyle))
            {
                float turnRate = Settings.turnRate * (Freestyle ? 1.4f : 1f);
                heading = Mathf.Clamp(heading + steer * turnRate * Time.fixedDeltaTime * (Grounded ? 1 : 1.5f) * (Time.time < stumbleUntil ? .35f : 1), -65, 65);
                float centerRate = Freestyle ? 70f : 25f;
                if (turn < .05f) heading = Mathf.MoveTowards(heading, 0, centerRate * Time.fixedDeltaTime);
            }
            Vector3 forward = HeadingForward();
            if (Grounded)
            {
                forward = Vector3.ProjectOnPlane(forward, hit.normal).normalized;
                Vector3 tangent = Vector3.ProjectOnPlane(body.velocity, hit.normal);
                Vector3 lateral = tangent - forward * Vector3.Dot(tangent, forward);
                Vector3 grip = -lateral * Settings.lateralGrip * (Freestyle ? 1.35f : 1f);
                // Steering should redirect momentum instead of acting as a strong brake.
                if (Freestyle && tangent.sqrMagnitude > .01f)
                    grip = Vector3.ProjectOnPlane(grip, tangent.normalized);
                body.AddForce(grip, ForceMode.Acceleration);
                if (Freestyle)
                {
                    Vector3 travel = tangent.sqrMagnitude > .04f ? tangent.normalized : forward;
                    if (!Input.Brake)
                    {
                        // Ease off slowly near top speed; digging in an edge still sheds speed.
                        float speed = tangent.magnitude;
                        float coastLoss = Mathf.Lerp(2.6f, .35f, Mathf.InverseLerp(CruiseSpeed * SpeedMultiplier, FullThrottleSpeed * SpeedMultiplier, speed));
                        float deceleration = Mathf.Lerp(coastLoss, 9.2f, Mathf.InverseLerp(.05f, 1f, turn));
                        float drive = Mathf.Clamp((SpeedCap - speed) * 1.6f, -deceleration * SpeedMultiplier, 6.2f * SpeedMultiplier);
                        Vector3 accelerationAxis = drive >= 0 && Vector3.Dot(travel, forward) < 0 ? forward : travel;
                        body.AddForce(accelerationAxis * (drive - Vector3.Dot(Route ? -RideUp * Physics.gravity.magnitude : Physics.gravity, accelerationAxis)), ForceMode.Acceleration);
                    }
                    body.AddForce(-hit.normal * (Route ? 12f : 3f), ForceMode.Acceleration);
                }
                else body.AddForce(forward * 1.5f - hit.normal * 3, ForceMode.Acceleration);
                if (Input.Brake)
                {
                    if (Freestyle)
                    {
                        // Counter slope gravity so an edged board can come to rest and stay there.
                        // Clamp the last braking step: drag alone leaves a permanent downhill creep.
                        Vector3 stopped = Vector3.MoveTowards(tangent, Vector3.zero,
                            Mathf.Max(2.5f, tangent.magnitude * Settings.brakeDrag) * Time.fixedDeltaTime);
                        body.AddForce((stopped - tangent) / Time.fixedDeltaTime
                            - Vector3.ProjectOnPlane(Route ? -RideUp * Physics.gravity.magnitude : Physics.gravity, hit.normal) - grip, ForceMode.Acceleration);
                    }
                    else body.AddForce(-tangent * Settings.brakeDrag, ForceMode.Acceleration);
                }
            }
            else if (Freestyle && Vector3.Dot(body.velocity, RideUp) < 0 && hadAir)
            {
                float glide = Mathf.InverseLerp(CruiseSpeed, FullThrottleSpeed, takeoffSpeed);
                body.AddForce(RideUp * Physics.gravity.magnitude * (.2f * glide), ForceMode.Acceleration);
            }
            bool jumped = jumpUntil >= Time.time && Time.time - lastGrounded <= .1f && Time.time > detachUntil;
            if (jumped)
            {
                float jump = Settings.jumpSpeed;
                if (Freestyle)
                {
                    bool ramp = Game.JumpIndexAt(body.position.x, body.position.z) > 0;
                    LastJumpHeight = FreestyleJumpHeight(ChargeSeconds, ramp);
                    if (Route) LastJumpHeight *= Route.jumpHeightMultiplier;
                    RampLandingAllowance = ramp ? 6.5f * Mathf.InverseLerp(HalfThrottleSpeed, FullThrottleSpeed, takeoffSpeed)
                        * Mathf.InverseLerp(1.2f, 3.6f, LastJumpHeight) : 0f;
                    jump = Mathf.Sqrt(2f * Physics.gravity.magnitude * LastJumpHeight);
                    ChargeSeconds = 0;
                }
                body.velocity = Vector3.ProjectOnPlane(body.velocity, GroundNormal) + GroundNormal * jump;
                jumpUntil = -10;
                lastGrounded = -10;
                detachUntil = Time.time + .2f;
                Grounded = false;
                hadAir = true;
                JumpCount++;
            }
            if (Skills)
            {
                float trickSteer = Freestyle && !Grounded ? Input.AirSteer : steer;
                Skills.Step(Time.fixedDeltaTime, Grounded, forward, GroundNormal, body.velocity,
                    Mathf.Max(0, -Vector3.Dot(previousVelocity, GroundNormal)), trickSteer, Input.ConsumeTrick(), Input.TrickHeld, Input.ConsumeSpin(),
                    !Input.JumpHeld && !Input.Brake && !Stumbling,
                    jumped, landingHeadingOffset, Input.ConsumeAirTrick(), Input.NoseHeld, Input.IndyHeld);
                previousAirYaw = currentAirYaw;
                currentAirYaw = Skills.VisualYaw;
            }
            if (Grounded) RampLandingAllowance = 0f;
            previousVelocity = body.velocity;
            if (!Running) return;
            // Limit tangential speed only; never suppress gravity during a fall.
            Vector3 capNormal = Freestyle && Grounded ? GroundNormal : RideUp;
            Vector3 planar = Vector3.ProjectOnPlane(body.velocity, capNormal);
            float cap = Freestyle ? FullThrottleSpeed * SpeedMultiplier : Settings.maxSpeed;
            if (planar.magnitude > cap)
                body.velocity = planar.normalized * cap + Vector3.Project(body.velocity, capNormal);
            if (Route ? Route.Outside(body.position) : Mathf.Abs(body.position.x) > (Freestyle ? 39f : 20f) || body.position.y < Game.HeightAt(body.position.x, body.position.z) - 8)
                Game.RequestRespawn(false);
        }
        public static float FreestyleSpeedTarget(float throttle, float turn)
        {
            float speed = throttle <= .5f ? Mathf.Lerp(CruiseSpeed, HalfThrottleSpeed, throttle * 2f)
                : Mathf.Lerp(HalfThrottleSpeed, FullThrottleSpeed, (throttle - .5f) * 2f);
            float loss = turn < .21f ? Mathf.Lerp(0f, .2f, Mathf.InverseLerp(.05f, .21f, turn))
                : turn < .55f ? Mathf.Lerp(.2f, .3f, Mathf.InverseLerp(.21f, .55f, turn))
                : Mathf.Lerp(.3f, .5f, Mathf.InverseLerp(.55f, 1f, turn));
            return speed * (1f - loss);
        }

        public static float FreestyleJumpHeight(float chargeSeconds, bool ramp)
        {
            float height = chargeSeconds <= 2f ? Mathf.Lerp(.6f, 1.2f, chargeSeconds / 2f)
                : Mathf.Lerp(1.2f, 1.8f, chargeSeconds - 2f);
            return height * (ramp ? 2f : 1f);
        }

        Vector3 HeadingForward() => Route ? Quaternion.AngleAxis(heading, RideUp) * Route.Forward : Quaternion.Euler(0, heading, 0) * Vector3.forward;

        void LateUpdate()
        {
            if (Route) Shader.SetGlobalVector(RiderPosition, RenderPosition);
            if (!Visual) return;
            Vector3 normal = Grounded ? GroundNormal : RideUp;
            if (UsesFreestyleRig)
            {
                // Keep visual slope alignment through one missed ground sample.
                if (!Grounded && Time.time - lastGrounded < .095f) normal = GroundNormal;
                // Smooth the board's tilt relative to the snow. The loop itself turns
                // the whole frame through 360 degrees and must not be damped as lean.
                if (Route) normal = Quaternion.Inverse(routeFrame) * normal;
                visualNormal = Vector3.Slerp(visualNormal, normal, 1f - Mathf.Exp(-12f * Time.deltaTime));
                normal = Route ? RenderFrame * visualNormal : visualNormal;
            }
            Vector3 renderedHeading = Route ? RenderFrame * Quaternion.Euler(0, heading, 0) * Vector3.forward : HeadingForward();
            Vector3 forward = Vector3.ProjectOnPlane(renderedHeading, normal).normalized;
            TravelForward = forward;
            // A switch stance yaws the model 180 degrees, reversing its local roll axis.
            float stanceRoll = Skills && Skills.Switch ? 1f : -1f;
            float roll = UsesFreestyleRig ? 0f : Input.Steer * stanceRoll * (Freestyle ? 28 : 22);
            Quaternion travelFrame = Quaternion.LookRotation(forward, normal);
            Quaternion target = travelFrame * Quaternion.Euler(0, Skills ? Skills.VisualYaw : 0, roll);
            float rotationFollow = Skills && (Skills.GroundSwitching || Skills.SettlingStance || Skills.AirSpinning) ? 20f : 10f;
            if (!Grounded && Skills && Skills.AirSpinning && !Skills.AligningLanding)
            {
                // Interpolate the unwrapped angle so fast spins always render along the commanded arc.
                float alpha = (Time.time - Time.fixedTime) / Time.fixedDeltaTime;
                float yaw = Mathf.Lerp(previousAirYaw, currentAirYaw, alpha);
                Visual.rotation = travelFrame * Quaternion.Euler(0f, yaw, 0f);
                if (Route) localBoardRotation = Quaternion.Inverse(RenderFrame) * Visual.rotation;
            }
            else if (Route)
            {
                localBoardRotation = Quaternion.Slerp(localBoardRotation, Quaternion.Inverse(RenderFrame) * target,
                    1f - Mathf.Exp(-rotationFollow * Time.deltaTime));
                Visual.rotation = RenderFrame * localBoardRotation;
            }
            else Visual.rotation = Quaternion.Slerp(Visual.rotation, target, 1 - Mathf.Exp(-rotationFollow * Time.deltaTime));
            Vector3 renderedForward = Quaternion.Inverse(travelFrame) * Visual.forward;
            VisualTrickYaw = Vector3.SignedAngle(Vector3.forward,
                Vector3.ProjectOnPlane(renderedForward, Vector3.up), Vector3.up);
        }

        public void ResetAt(Vector3 position)
        {
            body.position = position;
            lastTravelPosition = position;
            TravelSpeed = 0f;
            body.useGravity = !Route;
            body.rotation = Route ? Route.Rotation : Quaternion.identity;
            previousRoutePosition = routePosition = position;
            previousRouteFrame = routeFrame = body.rotation;
            localBoardRotation = Quaternion.identity;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = !Running;
            heading = 0; Grounded = false; hadAir = false;
            lastGrounded = jumpUntil = -10;
            detachUntil = Time.time + .1f;
            collisionUntil = Time.time + 1;
            previousVelocity = Vector3.zero; stumbleUntil = 0;
            RampLandingAllowance = 0f;
            visualNormal = Vector3.up;
            ChargeSeconds = 0; LastJumpHeight = 0; takeoffSpeed = 0; CarveLevel = "STRAIGHT"; SpeedCap = Freestyle ? CruiseSpeed * SpeedMultiplier : Settings.maxSpeed;
            if (Visual) Visual.rotation = body.rotation;
            VisualTrickYaw = 0f;
            previousAirYaw = currentAirYaw = Skills ? Skills.VisualYaw : 0f;
            TravelForward = Route ? Route.Forward : Vector3.forward;
        }
        public void SetRunning(bool value)
        {
            if (Running != value)
            {
                lastTravelPosition = body.position;
                if (Route)
                {
                    previousRoutePosition = routePosition = body.position;
                    previousRouteFrame = routeFrame = Route.Rotation;
                }
                TravelSpeed = 0f;
            }
            Running = value;
            body.isKinematic = !value;
        }
        public void ApplyStumble()
        {
            body.velocity = Vector3.ProjectOnPlane(body.velocity, GroundNormal) * .7f + Vector3.Project(body.velocity, GroundNormal);
            stumbleUntil = Time.time + .35f;
        }
        void OnTriggerEnter(Collider other)
        {
            if (Running && Route) Route.Touch(other);
        }
        void OnCollisionEnter(Collision collision)
        {
            if (!Running || collision.gameObject.layer == 8 || Time.time < collisionUntil) return;
            collisionUntil = Time.time + .75f;
            if (collision.relativeVelocity.magnitude > 7) Game.RequestRespawn(false);
        }
        void OnDestroy() { if (contactMaterial) Destroy(contactMaterial); }
    }
}
