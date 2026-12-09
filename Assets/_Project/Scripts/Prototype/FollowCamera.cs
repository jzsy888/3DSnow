using UnityEngine;

namespace SnowGame.Prototype
{
    public sealed class FollowCamera : MonoBehaviour
    {
        static readonly Vector3 FreestyleOffset = new Vector3(0f, 2.7f, -4.7f);
        static readonly Vector3 ClassicOffset = new Vector3(0, 4, -8);
        public SnowboardMotor Target;
        Camera view;
        float freestyleAnchorHeight;
        float boomLength;
        Vector3 routeAnchor;
        void Awake() { view = GetComponent<Camera>(); }
        public void Snap()
        {
            if (Target.Freestyle)
            {
                freestyleAnchorHeight = Target.transform.position.y;
                boomLength = float.PositiveInfinity;
                FollowFreestyle(0, true);
                return;
            }
            transform.position = Target.transform.position + ClassicOffset;
            transform.LookAt(Target.transform.position + new Vector3(0, .5f, 5));
        }
        void LateUpdate()
        {
            if (!Target) return;
            if (Target.Freestyle)
            {
                FollowFreestyle(Time.deltaTime, false);
                return;
            }
            Vector3 focus = Target.transform.position + Vector3.up;
            Vector3 desired = Target.transform.position + ClassicOffset;
            Vector3 delta = desired - focus;
            desired = focus + delta.normalized * ClearDistance(focus, delta);
            transform.position = Vector3.Lerp(transform.position, desired, 1 - Mathf.Exp(-7 * Time.deltaTime));
            Quaternion look = Quaternion.LookRotation(Target.transform.position + new Vector3(0, .5f, 5f) - transform.position);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, 1 - Mathf.Exp(-8 * Time.deltaTime));
            view.fieldOfView = Mathf.Lerp(view.fieldOfView, 55 + Mathf.Clamp01(Target.Speed / 20) * 10, Time.deltaTime * 3);
        }

        void FollowFreestyle(float dt, bool snap)
        {
            Vector3 rider = Target.RenderPosition;
            var route = Target.Game.TimeRide;
            // Follow the interpolated rigidbody pose at display time, including through the loop.
            Quaternion frame = route ? Target.RenderFrame : Quaternion.identity;
            Vector3 focus = rider + frame * Vector3.up;
            float speed = Mathf.Clamp01(Target.Speed / SnowboardMotor.FullThrottleSpeed);
            // Keep the rider on the centerline and smooth the camera height over the snow.
            freestyleAnchorHeight = Mathf.Lerp(freestyleAnchorHeight, rider.y, 1 - Mathf.Exp(-12f * dt));
            freestyleAnchorHeight = Mathf.Clamp(freestyleAnchorHeight, rider.y - .35f, rider.y + .35f);
            Vector3 delta = new Vector3(rider.x, freestyleAnchorHeight, rider.z) + FreestyleOffset - focus;
            if (route)
            {
                Vector3 up = frame * Vector3.up;
                float heightError = snap ? 0f : Mathf.Clamp(Vector3.Dot(routeAnchor - rider, up), -.2f, .2f);
                routeAnchor = rider + up * (heightError * Mathf.Exp(-16f * dt));
                delta = routeAnchor + frame * FreestyleOffset - focus;
            }
            float clearDistance = ClearDistance(focus, delta);
            // Pull in immediately at an obstacle and ease back out when the path clears.
            boomLength = snap || clearDistance < boomLength ? clearDistance
                : Mathf.Lerp(boomLength, clearDistance, 1 - Mathf.Exp(-8f * dt));
            transform.position = focus + delta.normalized * boomLength;
            Quaternion look = Quaternion.LookRotation(rider + frame * new Vector3(0, -.35f, Mathf.Lerp(2f, 3.2f, speed)) - transform.position, frame * Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, snap ? 1f : 1 - Mathf.Exp(-13f * dt));
            view.fieldOfView = Mathf.Lerp(view.fieldOfView, Mathf.Lerp(47f, 52f, speed), snap ? 1f : 1 - Mathf.Exp(-4f * dt));
        }

        static float ClearDistance(Vector3 origin, Vector3 delta)
        {
            float distance = delta.magnitude;
            return Physics.SphereCast(origin, .3f, delta.normalized, out var hit, distance,
                (1 << 8) | (1 << 9), QueryTriggerInteraction.Ignore)
                ? Mathf.Max(.02f, hit.distance - .03f) : distance;
        }
    }
}
